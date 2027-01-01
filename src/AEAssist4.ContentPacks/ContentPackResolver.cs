using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包 Pack v2 三层惰性解析入口：加载一个或多个内容包（逐包完整校验，损坏包整包拒绝），
/// 在 <see cref="ContentPackValidationMode.IndexOnly"/> 模式下启动仅解析 L0 <c>pack.json</c>
/// （0 个 L1 索引/分桶、0 个 L2 职业分片加载），按查询维度（副本键 / territoryId / cfcId / encounterId / acrId / scriptKey / 角色）
/// 仅校验并加载命中的 L1 与 L2 分片，绝不拉起无关副本或其余职业分片。
/// 所有条目只允许 <c>root=bundle</c>（包自身物理根）；折叠在 <c>jobAxis.files[]</c> 内的职业阶段脚本在查询时复核路径与 SHA-256；
/// 不同 sourceId 的同名同哈希条目并存不折叠；官方包允许按需解析 <c>static:overworld/registry</c> 与 <c>overworldScript</c>（<c>removed_*</c> 恒拒绝），无旧根回退。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Lazy L1/L2 index loading cache guarded by lock for deterministic on-demand materialization and parallel test safety.")]
public sealed class ContentPackResolver
{
    private sealed class PendingJobShard(
        ContentPackJobShardDescriptor descriptor,
        PendingDutyIndex parentDuty)
    {
        public ContentPackJobShardDescriptor Descriptor { get; } = descriptor;
        public PendingDutyIndex ParentDuty { get; } = parentDuty;
        public bool IsLoaded { get; set; }
    }

    private sealed class PendingDutyIndex(
        ContentPackDutyIndexDescriptor descriptor,
        string packDirectory,
        ContentPackRoots roots,
        HashSet<string> overworldKeys)
    {
        public ContentPackDutyIndexDescriptor Descriptor { get; } = descriptor;
        public string PackDirectory { get; } = packDirectory;
        public ContentPackRoots Roots { get; } = roots;
        public HashSet<string> OverworldKeys { get; } = overworldKeys;
        public bool IsLoaded { get; set; }
        public ContentPackEntry? LoadedEncounterAxis { get; set; }
        public List<PendingJobShard> JobShards { get; } = [];
    }

    private sealed class PendingBucketIndex(
        ContentPackBucketDescriptor descriptor,
        string packDirectory,
        ContentPackRoots roots,
        HashSet<string> overworldKeys)
    {
        public ContentPackBucketDescriptor Descriptor { get; } = descriptor;
        public string PackDirectory { get; } = packDirectory;
        public ContentPackRoots Roots { get; } = roots;
        public HashSet<string> OverworldKeys { get; } = overworldKeys;
        public bool IsLoaded { get; set; }
    }

    private readonly object _shardLock = new();
    private readonly List<ContentPackEntry> _entries;
    private readonly HashSet<string> _loadedIdentityKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<ContentPackLoadedSource> _sources;
    private readonly IReadOnlyList<ContentPackValidationIssue> _loadIssues;
    private readonly Dictionary<string, ContentPackRoots> _rootsByPackId;
    private readonly HashSet<string> _overworldKeys;
    private readonly int _activeSourceIdCount;
    private readonly IReadOnlyList<ContentPackDutyIndexDescriptor> _declaredDutyIndexes;
    private readonly IReadOnlyList<ContentPackBucketDescriptor> _declaredBuckets;
    private readonly int _declaredJobShardCount;
    private readonly List<PendingDutyIndex> _pendingDutyIndexes;
    private readonly List<PendingBucketIndex> _pendingBuckets;
    private int _loadedDutyIndexCount;
    private int _loadedBucketCount;
    private int _loadedJobShardCount;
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
    private readonly Dictionary<uint, List<ContentPackEntry>> _flowsByTerritory = [];
    private readonly Dictionary<uint, List<ContentPackEntry>> _flowsByConditionId = [];
    private readonly Dictionary<string, List<ContentPackEntry>> _flowScriptsByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(ContentPackEntry Axis, ContentPackFile File)>> _foldedJobScriptsByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(ContentPackEntry Axis, ContentPackFile File)>> _foldedJobScriptsByDutyRelPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(ContentPackEntry Axis, ContentPackFile File)> _foldedJobScriptsAll = [];

    private ContentPackResolver(
        List<ContentPackEntry> entries,
        IReadOnlyList<ContentPackLoadedSource> sources,
        IReadOnlyList<ContentPackValidationIssue> loadIssues,
        Dictionary<string, ContentPackRoots> rootsByPackId,
        HashSet<string> overworldKeys,
        int activeSourceIdCount,
        IReadOnlyList<ContentPackDutyIndexDescriptor> declaredDutyIndexes,
        IReadOnlyList<ContentPackBucketDescriptor> declaredBuckets,
        int declaredJobShardCount,
        List<PendingDutyIndex> pendingDutyIndexes,
        List<PendingBucketIndex> pendingBuckets,
        int initialLoadedDutyIndexCount,
        int initialLoadedBucketCount,
        int initialLoadedJobShardCount,
        ContentPackValidationMode validationMode)
    {
        _entries = entries;
        _sources = sources;
        _loadIssues = loadIssues;
        _rootsByPackId = rootsByPackId;
        _overworldKeys = overworldKeys;
        _activeSourceIdCount = activeSourceIdCount;
        _declaredDutyIndexes = declaredDutyIndexes;
        _declaredBuckets = declaredBuckets;
        _declaredJobShardCount = declaredJobShardCount;
        _pendingDutyIndexes = pendingDutyIndexes;
        _pendingBuckets = pendingBuckets;
        _loadedDutyIndexCount = initialLoadedDutyIndexCount;
        _loadedBucketCount = initialLoadedBucketCount;
        _loadedJobShardCount = initialLoadedJobShardCount;
        ValidationMode = validationMode;
        foreach (var entry in entries)
            _loadedIdentityKeys.Add(IdentityKey(entry));
        BuildIndexes(entries);
    }

    /// <summary>所有通过完整校验且未发生同源冲突的包条目（访问时按需物化全部 L1/L2 并按规范序排序）。</summary>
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

    /// <summary>L0 声明的高难副本 L1 索引总数。</summary>
    public int DeclaredDutyIndexCount => _declaredDutyIndexes.Count;

    /// <summary>当前已校验并加载进内存的高难副本 L1 索引数量。</summary>
    public int LoadedDutyIndexCount
    {
        get
        {
            lock (_shardLock)
                return _loadedDutyIndexCount;
        }
    }

    /// <summary>L0 声明的常规副本资料片分桶 L1 索引总数。</summary>
    public int DeclaredBucketCount => _declaredBuckets.Count;

    /// <summary>当前已校验并加载进内存的常规副本资料片分桶 L1 索引数量。</summary>
    public int LoadedBucketCount
    {
        get
        {
            lock (_shardLock)
                return _loadedBucketCount;
        }
    }

    /// <summary>L0 声明的 L2 职业轴分片总数（来自全部 <c>dutyIndexes[].jobShardCount</c> 之和）。</summary>
    public int DeclaredJobShardCount => _declaredJobShardCount;

    /// <summary>当前已校验并加载进内存的 L2 职业轴分片数量。</summary>
    public int LoadedJobShardCount
    {
        get
        {
            lock (_shardLock)
                return _loadedJobShardCount;
        }
    }

    /// <summary>已声明的全部 L1 与 L2 索引/分片文件总数。</summary>
    public int DeclaredShardCount => _declaredDutyIndexes.Count + _declaredBuckets.Count + _declaredJobShardCount;

    /// <summary>当前已校验并加载进内存的全部 L1 与 L2 索引/分片文件数量（<see cref="ContentPackValidationMode.IndexOnly"/> 启动为 0）。</summary>
    public int LoadedShardCount
    {
        get
        {
            lock (_shardLock)
                return _loadedDutyIndexCount + _loadedBucketCount + _loadedJobShardCount;
        }
    }

    /// <summary>L0 根清单声明的高难副本 L1 索引描述符集合。</summary>
    public IReadOnlyList<ContentPackDutyIndexDescriptor> DutyIndexes => _declaredDutyIndexes;

    /// <summary>L0 根清单声明的常规副本分桶 L1 索引描述符集合。</summary>
    public IReadOnlyList<ContentPackBucketDescriptor> DutyBuckets => _declaredBuckets;

    /// <summary>本次加载的每个来源及其校验结果（含失败的来源）。</summary>
    public IReadOnlyList<ContentPackLoadedSource> Sources => _sources;

    /// <summary>打包加载/合并阶段的问题（整包校验失败或跨包同源冲突）。</summary>
    public IReadOnlyList<ContentPackValidationIssue> LoadIssues => _loadIssues;

    /// <summary>是否没有任何可用内容包条目（不触发惰性 L1/L2 读盘）。</summary>
    public bool IsEmpty
    {
        get
        {
            lock (_shardLock)
            {
                if (_entries.Count > 0)
                    return false;
                for (var i = 0; i < _pendingDutyIndexes.Count; i++)
                {
                    var d = _pendingDutyIndexes[i];
                    if (!d.IsLoaded && (d.Descriptor.EntryCount > 0 || d.Descriptor.JobShardCount > 0))
                        return false;
                    for (var j = 0; j < d.JobShards.Count; j++)
                    {
                        if (!d.JobShards[j].IsLoaded && d.JobShards[j].Descriptor.EntryCount > 0)
                            return false;
                    }
                }

                for (var i = 0; i < _pendingBuckets.Count; i++)
                {
                    if (!_pendingBuckets[i].IsLoaded && _pendingBuckets[i].Descriptor.EntryCount > 0)
                        return false;
                }

                return true;
            }
        }
    }

    /// <summary>立即校验并加载全部尚未加载的 L1 与 L2 索引/分片。</summary>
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
            var sourceOverworld = ContentPackValidator.LoadOverworldKeys(roots.OverworldRegistryPath);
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

        var distinctSourceIds = activeSources
            .Select(s => s.Loaded.Validation.SourceId ?? string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        // IndexOnly 模式下若同一 sourceId 出现在多个包且任一包带 L1 索引，则预先物化这些同源包以维持精确的跨包同源冲突排除。
        var sharedSourceIds = activeSources
            .GroupBy(s => s.Loaded.Validation.SourceId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && g.Any(s => s.Loaded.Validation.DutyIndexes.Count > 0 || s.Loaded.Validation.DutyBuckets.Count > 0))
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rootsByPackId = new Dictionary<string, ContentPackRoots>(StringComparer.OrdinalIgnoreCase);
        var declaredDutyIndexes = new List<ContentPackDutyIndexDescriptor>();
        var declaredBuckets = new List<ContentPackBucketDescriptor>();
        var declaredJobShardCount = 0;
        var pendingDutyIndexes = new List<PendingDutyIndex>();
        var pendingBuckets = new List<PendingBucketIndex>();
        var candidates = new List<ContentPackEntry>();
        var loadedDutyIndexCount = 0;
        var loadedBucketCount = 0;
        var loadedJobShardCount = 0;

        foreach (var (loaded, sourceOverworld) in activeSources)
        {
            var val = loaded.Validation;
            var packId = val.PackId ?? string.Empty;
            var sourceId = val.SourceId ?? string.Empty;
            var packDir = Path.GetFullPath(loaded.Source.PackDirectory);
            var packRoots = new ContentPackRoots(packDir);
            rootsByPackId[packId] = packRoots;

            declaredDutyIndexes.AddRange(val.DutyIndexes);
            declaredBuckets.AddRange(val.DutyBuckets);
            for (var i = 0; i < val.DutyIndexes.Count; i++)
                declaredJobShardCount += val.DutyIndexes[i].JobShardCount;

            candidates.AddRange(val.Entries);

            if (validationMode == ContentPackValidationMode.Full)
            {
                loadedDutyIndexCount += val.DutyIndexes.Count;
                loadedBucketCount += val.DutyBuckets.Count;
                loadedJobShardCount += val.JobShards.Count;
                continue;
            }

            if (sharedSourceIds.Contains(sourceId))
            {
                foreach (var dutyDesc in val.DutyIndexes)
                {
                    if (ContentPackValidator.TryLoadAndValidateDutyIndex(
                            packDir, packRoots, dutyDesc, sourceOverworld, verifyFiles: false,
                            out var dutyEntries, out var dutyJobShards, out var dutyIssues))
                    {
                        candidates.AddRange(dutyEntries);
                        loadedDutyIndexCount++;
                        var encAxis = dutyEntries.FirstOrDefault(e => e.Role == ContentPackRoles.EncounterAxis);
                        foreach (var js in dutyJobShards)
                        {
                            if (ContentPackValidator.TryLoadAndValidateJobShard(
                                    packDir, packRoots, js, sourceOverworld, encAxis, verifyFiles: false,
                                    out var jobEntries, out var jobIssues))
                            {
                                candidates.AddRange(jobEntries);
                                loadedJobShardCount++;
                            }
                            else
                            {
                                issues.AddRange(jobIssues);
                            }
                        }
                    }
                    else
                    {
                        issues.AddRange(dutyIssues);
                    }
                }

                foreach (var bucketDesc in val.DutyBuckets)
                {
                    if (ContentPackValidator.TryLoadAndValidateBucketIndex(
                            packDir, packRoots, bucketDesc, sourceOverworld, verifyFiles: false,
                            out var bucketEntries, out var bucketIssues))
                    {
                        candidates.AddRange(bucketEntries);
                        loadedBucketCount++;
                    }
                    else
                    {
                        issues.AddRange(bucketIssues);
                    }
                }
            }
            else
            {
                foreach (var dutyDesc in val.DutyIndexes)
                    pendingDutyIndexes.Add(new PendingDutyIndex(dutyDesc, packDir, packRoots, sourceOverworld));
                foreach (var bucketDesc in val.DutyBuckets)
                    pendingBuckets.Add(new PendingBucketIndex(bucketDesc, packDir, packRoots, sourceOverworld));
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
            distinctSourceIds,
            declaredDutyIndexes,
            declaredBuckets,
            declaredJobShardCount,
            pendingDutyIndexes,
            pendingBuckets,
            loadedDutyIndexCount,
            loadedBucketCount,
            loadedJobShardCount,
            validationMode);
    }

    /// <summary>判断 dutyKey 是否属于已移除历史条目（任何情况下都不得激活）。</summary>
    public static bool IsRemovedOverworldDutyKey(string? dutyKey) =>
        !string.IsNullOrWhiteSpace(dutyKey) && dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断 dutyKey 是否属于野外登记组（仅官方包的 overworldScript 可解析；removed_* 恒拒绝）。</summary>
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

    private static bool IsAllowedOverworldQuery(string dutyKey, string role, string? variant) =>
        (string.Equals(role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase)
            && !IsRemovedOverworldDutyKey(dutyKey))
        || (string.Equals(dutyKey, "@global", StringComparison.Ordinal)
            && string.Equals(role, ContentPackRoles.Static, StringComparison.OrdinalIgnoreCase)
            && string.Equals(variant, "overworld/registry", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 解析单个身份：包内唯一命中且路径/哈希复核通过 → Pack；
    /// 跨越多个来源且未指定 sourceId → 歧义未解析；<c>removed_*</c> → 恒拒绝（overworld-removed）；
    /// 非官方包/非 <c>overworldScript</c> 角色查询野外键 → 永不解析（overworld-legacy-only）；其余 NotFound。
    /// 仅加载匹配该 <paramref name="dutyKey"/> 与 <paramref name="role"/> 的至多 1 个 L1（以及当 <c>role==jobAxis</c> 时的匹配 L2）。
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

        if (IsRemovedOverworldDutyKey(dutyKey))
        {
            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "overworld-removed");
            return false;
        }

        if (IsOverworldDutyKey(dutyKey) && !IsAllowedOverworldQuery(dutyKey, role, variant))
        {
            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "overworld-legacy-only");
            return false;
        }

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureLoadedForDutyAndRoleCore(dutyKey, role, variant, sourceId);
            matches = FindPackMatchesCore(dutyKey, role, variant, sourceId);
        }

        return FinalizeSingleMatch(matches, dutyKey, role, variant, out resolution);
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
    /// </summary>
    public IReadOnlyList<ContentPackResolution> ResolveAll(
        string dutyKey,
        string role,
        string? variant = null,
        string? sourceId = null)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return [];
        if (IsRemovedOverworldDutyKey(dutyKey))
            return [];
        if (IsOverworldDutyKey(dutyKey) && !IsAllowedOverworldQuery(dutyKey, role, variant))
            return [];

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureLoadedForDutyAndRoleCore(dutyKey, role, variant, sourceId);
            matches = FindPackMatchesCore(dutyKey, role, variant, sourceId);
        }

        var results = new List<ContentPackResolution>();
        foreach (var entry in matches)
        {
            if (entry.Role == ContentPackRoles.OverworldScript
                && (string.Equals(entry.OverworldCategory, "removed", StringComparison.OrdinalIgnoreCase)
                    || IsRemovedOverworldDutyKey(entry.DutyKey)
                    || !string.Equals(entry.PackId, "_official", StringComparison.Ordinal)))
                continue;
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

    /// <summary>按角色获取已通过加载校验的全部条目（仅加载声明该角色的 L1；非 <c>jobAxis</c> 角色零 L2 加载）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEntriesByRole(string role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return [];
        lock (_shardLock)
        {
            EnsureLoadedForRoleCore(role);
            return _entriesByRole.TryGetValue(role, out var bucket) ? bucket.ToArray() : [];
        }
    }

    /// <summary>按 (dutyKey, role) 获取已通过加载校验的全部条目（至多加载匹配的 1 个 L1；仅 <c>jobAxis</c> 加载该副本 L2）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEntriesByDutyAndRole(string dutyKey, string role)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return [];
        lock (_shardLock)
        {
            EnsureLoadedForDutyAndRoleCore(dutyKey, role, variant: null, sourceId: null);
            return _entriesByDutyAndRole.TryGetValue((dutyKey, role), out var bucket) ? bucket.ToArray() : [];
        }
    }

    /// <summary>Find an unambiguous encounter script without materializing unrelated shards.</summary>
    public string? GetEncounterScriptDutyKey(uint territoryId)
    {
        if (territoryId == 0u)
            return null;
        lock (_shardLock)
        {
            EnsureDutyIndexesMatchingCore(d => d.TerritoryId == territoryId
                && ContainsIgnoreCase(d.Roles, ContentPackRoles.EncounterScript));
            EnsureBucketsMatchingCore(b => b.TerritoryIds.Contains(territoryId)
                && ContainsIgnoreCase(b.Roles, ContentPackRoles.EncounterScript));
            if (!_entriesByRole.TryGetValue(ContentPackRoles.EncounterScript, out var scripts))
                return null;

            string? dutyKey = null;
            foreach (var script in scripts)
            {
                if (script.TerritoryId != territoryId || script.Variant != "main")
                    continue;
                if (dutyKey is not null && !string.Equals(dutyKey, script.DutyKey, StringComparison.OrdinalIgnoreCase))
                    return null;
                dutyKey = script.DutyKey;
            }

            return dutyKey;
        }
    }

    /// <summary>按 territoryId 获取副本轴条目（territoryId 非 0 时至多加载匹配的 1 个 L1 高难索引，0 个 L2）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEncounterAxes(uint territoryId = 0u)
    {
        lock (_shardLock)
        {
            EnsureDutyIndexesMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.EncounterAxis)
                && (territoryId == 0u || d.TerritoryId is null or 0u || d.TerritoryId == territoryId));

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

    /// <summary>按 (acrId, territoryId) 获取职业轴条目（territoryId 非 0 时仅加载匹配的 1 个 L1 副本索引与 1 个 L2 职业分片）。</summary>
    public IReadOnlyList<ContentPackEntry> GetJobAxes(string acrId, uint territoryId = 0u)
    {
        if (string.IsNullOrWhiteSpace(acrId))
            return [];
        lock (_shardLock)
        {
            EnsureJobShardsMatchingCore(
                dutyPredicate: d =>
                    ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                    && (territoryId == 0u || d.TerritoryId is null or 0u || d.TerritoryId == territoryId),
                acrIdFilter: acrId);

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

    /// <summary>按 encounterId 查询副本轴（至多加载匹配的 1 个 L1 高难索引，0 个 L2）。</summary>
    public bool TryResolveEncounterAxis(string encounterId, out ContentPackResolution resolution)
        => TryResolveEncounterAxis(encounterId, sourceId: null, out resolution);

    /// <summary>按 (encounterId, sourceId?) 查询副本轴。</summary>
    public bool TryResolveEncounterAxis(string encounterId, string? sourceId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(encounterId ?? string.Empty, ContentPackRoles.EncounterAxis, encounterId, "unresolved");
        if (string.IsNullOrWhiteSpace(encounterId))
            return false;

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureDutyIndexesMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.EncounterAxis)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                && (string.IsNullOrWhiteSpace(d.EncounterId)
                    || string.Equals(d.EncounterId, encounterId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(d.DutyKey, encounterId, StringComparison.OrdinalIgnoreCase)));
            matches = FilterBySourceId(_encounterAxesByEncounterId.TryGetValue(encounterId, out var list) ? list : null, sourceId);
        }

        return FinalizeSingleMatch(matches, encounterId, ContentPackRoles.EncounterAxis, encounterId, out resolution);
    }

    /// <summary>按 (encounterId, acrId) 查询职业轴（仅加载匹配的 1 个 L1 副本索引与 1 个 L2 职业分片）。</summary>
    public bool TryResolveJobAxis(string encounterId, string acrId, out ContentPackResolution resolution)
        => TryResolveJobAxis(encounterId, acrId, sourceId: null, out resolution);

    /// <summary>按 (encounterId, acrId, sourceId?) 查询职业轴。</summary>
    public bool TryResolveJobAxis(string encounterId, string acrId, string? sourceId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(encounterId ?? string.Empty, ContentPackRoles.JobAxis, acrId, "unresolved");
        if (string.IsNullOrWhiteSpace(encounterId) || string.IsNullOrWhiteSpace(acrId))
            return false;

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureJobShardsMatchingCore(
                dutyPredicate: d =>
                    ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                    && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                    && (string.IsNullOrWhiteSpace(d.EncounterId)
                        || string.Equals(d.EncounterId, encounterId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.DutyKey, encounterId, StringComparison.OrdinalIgnoreCase)),
                acrIdFilter: acrId);
            matches = FilterBySourceId(_jobAxesByEncounterAndAcr.TryGetValue((encounterId, acrId), out var list) ? list : null, sourceId);
        }

        return FinalizeSingleMatch(matches, encounterId, ContentPackRoles.JobAxis, acrId, out resolution);
    }

    /// <summary>
    /// 按相对路径（<c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;file&gt;.cs</c> 或尾部子路径）
    /// 在折叠的 <c>jobAxis.files[]</c> 中查询唯一阶段脚本并复核根内路径、重解析点与文件 SHA-256。
    /// 命中路径提示时仅加载匹配的 1 个 L1 与 1 个 L2 职业分片。
    /// </summary>
    public bool TryResolveJobScriptByRelativePath(string relativePath, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(relativePath ?? string.Empty, ContentPackRoles.JobAxis, relativePath, "unresolved");
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0)
            return false;

        List<(ContentPackEntry Axis, ContentPackFile File)>? matches;
        lock (_shardLock)
        {
            // 1) 先查已加载的折叠脚本索引（切图后目标 L1+L2 已常驻时零额外读盘）。
            matches = FindFoldedJobScriptMatchesCore(normalized);

            // 2) 未命中时从路径 duties/<dutyKey>/timeline/jobs/<acrId>/<file>.cs 提取提示，仅加载 1 个 L1 + 1 个 L2。
            string? hintDutyKey = null;
            string? hintAcrId = null;
            if (matches is null)
            {
                TryExtractJobScriptHints(normalized, out hintDutyKey, out hintAcrId);
                if (hintDutyKey is not null || hintAcrId is not null)
                {
                    var loadedAny = EnsureJobShardsMatchingCore(
                        dutyPredicate: d =>
                            ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                            && (hintDutyKey is null
                                || string.Equals(d.DutyKey, hintDutyKey, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(d.EncounterId, hintDutyKey, StringComparison.OrdinalIgnoreCase)),
                        acrIdFilter: hintAcrId);
                    if (loadedAny)
                        matches = FindFoldedJobScriptMatchesCore(normalized);
                }
            }

            // 3) 兜底：仅当路径不含任何 (dutyKey, acrId) 提示段时，再加载其余 jobAxis L2 分片后重试；
            //    已按标准路径提示定向加载目标 L1+L2 仍未命中即不存在，绝不拉起其余副本或其余职业分片。
            if (matches is null && hintDutyKey is null && hintAcrId is null && EnsureLoadedForRoleCore(ContentPackRoles.JobAxis))
                matches = FindFoldedJobScriptMatchesCore(normalized);
        }

        if (matches is null || matches.Count == 0)
        {
            resolution = ContentPackResolution.NotFound(relativePath, ContentPackRoles.JobAxis, relativePath, "not-found");
            return false;
        }

        if (matches.Count > 1)
        {
            resolution = ContentPackResolution.NotFound(relativePath, ContentPackRoles.JobAxis, relativePath, "ambiguous-sources");
            return false;
        }

        var (axis, scriptFile) = matches[0];
        if (!TryValidateFoldedFile(axis, scriptFile, out var absolutePath, out var invalidReason))
        {
            resolution = ContentPackResolution.NotFound(axis.DutyKey, ContentPackRoles.JobAxis, $"{axis.AcrId}/{StemOf(scriptFile.Path)}", $"pack-entry-invalid:{invalidReason}");
            return false;
        }

        resolution = new ContentPackResolution(
            ContentPackResolutionKind.Pack,
            axis.DutyKey,
            ContentPackRoles.JobAxis,
            $"{axis.AcrId}/{StemOf(scriptFile.Path)}",
            axis.SourceId,
            axis.PackId,
            axis.RootAlias,
            scriptFile.Path,
            absolutePath,
            axis,
            null);
        return true;
    }

    /// <summary>按 (dutyKey, acrId, fileName) 精确查询折叠在 <c>jobAxis.files[]</c> 内的职业阶段脚本并复核路径与 SHA-256。</summary>
    public bool TryResolveJobScript(string dutyKey, string acrId, string fileName, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(dutyKey ?? string.Empty, ContentPackRoles.JobAxis, $"{acrId}/{fileName}", "unresolved");
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(fileName))
            return false;
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains("..", StringComparison.Ordinal))
            return false;

        return TryResolveJobScriptByRelativePath($"duties/{dutyKey}/timeline/jobs/{acrId}/{fileName}", out resolution);
    }

    /// <summary>
    /// 按 territoryId 惰性解析 DutyFlow 流程 JSON（检查 L0 <c>dutyIndexes[]</c> + <c>dutyBuckets[]</c> 中同时声明
    /// <c>flow</c> 角色且覆盖 <paramref name="territoryId"/> 的至多 1 个 L1；无流程区域加载 0 个 L1，仅复核该 1 份 <c>flow.json</c> 哈希）。
    /// </summary>
    public bool TryResolveFlowByTerritory(uint territoryId, out ContentPackResolution resolution)
        => TryResolveFlowByTerritory(territoryId, sourceId: null, out resolution);

    /// <summary>按 (territoryId, sourceId?) 惰性解析 DutyFlow 流程 JSON。</summary>
    public bool TryResolveFlowByTerritory(uint territoryId, string? sourceId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(string.Empty, ContentPackRoles.Flow, "default", "not-found");
        if (territoryId == 0u)
            return false;

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureDutyIndexesMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.Flow)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                && (d.TerritoryId is null or 0u || d.TerritoryId == territoryId));

            EnsureBucketsMatchingCore(b =>
                ContainsIgnoreCase(b.Roles, ContentPackRoles.Flow)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(b.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                && b.TerritoryIds.Contains(territoryId));

            matches = FilterBySourceId(_flowsByTerritory.TryGetValue(territoryId, out var list) ? list : null, sourceId);
        }

        return FinalizeSingleMatch(matches, matches.Count == 1 ? matches[0].DutyKey : string.Empty, ContentPackRoles.Flow, "default", out resolution);
    }

    /// <summary>
    /// 按 ContentFinderConditionId 惰性解析 DutyFlow 流程 JSON：优先 O(1) 命中已加载缓存，
    /// 未命中时仅按需加载声明 <c>flow</c> 角色的 L1 索引/分桶（零 L2 职业分片加载）。
    /// </summary>
    public bool TryResolveFlowByConditionId(uint cfcId, out ContentPackResolution resolution)
        => TryResolveFlowByConditionId(cfcId, sourceId: null, out resolution);

    /// <summary>按 (cfcId, sourceId?) 惰性解析 DutyFlow 流程 JSON。</summary>
    public bool TryResolveFlowByConditionId(uint cfcId, string? sourceId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(string.Empty, ContentPackRoles.Flow, "default", "not-found");
        if (cfcId == 0u)
            return false;

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            var canStopEarly = _activeSourceIdCount <= 1 || !string.IsNullOrWhiteSpace(sourceId);
            matches = FilterBySourceId(_flowsByConditionId.TryGetValue(cfcId, out var existing) ? existing : null, sourceId);

            if (!canStopEarly || matches.Count == 0)
            {
                EnsureDutyIndexesMatchingCore(d =>
                    ContainsIgnoreCase(d.Roles, ContentPackRoles.Flow)
                    && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                    && (d.CfcId is null or 0u || d.CfcId == cfcId));
                matches = FilterBySourceId(_flowsByConditionId.TryGetValue(cfcId, out var afterDuty) ? afterDuty : null, sourceId);
            }

            if (!canStopEarly || matches.Count == 0)
            {
                for (var i = 0; i < _pendingBuckets.Count; i++)
                {
                    var pending = _pendingBuckets[i];
                    if (pending.IsLoaded)
                        continue;
                    if (!ContainsIgnoreCase(pending.Descriptor.Roles, ContentPackRoles.Flow))
                        continue;
                    if (!string.IsNullOrWhiteSpace(sourceId) && !string.Equals(pending.Descriptor.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (TryMaterializeBucketCore(pending) && canStopEarly)
                    {
                        matches = FilterBySourceId(_flowsByConditionId.TryGetValue(cfcId, out var found) ? found : null, sourceId);
                        if (matches.Count > 0)
                            break;
                    }
                }

                matches = FilterBySourceId(_flowsByConditionId.TryGetValue(cfcId, out var finalList) ? finalList : null, sourceId);
            }
        }

        return FinalizeSingleMatch(matches, matches.Count == 1 ? matches[0].DutyKey : string.Empty, ContentPackRoles.Flow, "default", out resolution);
    }

    /// <summary>按 flow scriptKey 惰性解析流程脚本条目（按 L0 <c>roles</c> 与 <c>scriptKeys[]</c> 精确过滤，至多加载 1 个 L1）。</summary>
    public bool TryResolveFlowScript(string scriptKey, out ContentPackResolution resolution)
        => TryResolveFlowScript(scriptKey, dutyKey: null, territoryId: 0u, sourceId: null, out resolution);

    /// <summary>按 (scriptKey, dutyKey?, territoryId) 惰性解析流程脚本条目（至多加载 1 个 L1，0 个 L2）。</summary>
    public bool TryResolveFlowScript(string scriptKey, string? dutyKey, uint territoryId, out ContentPackResolution resolution)
        => TryResolveFlowScript(scriptKey, dutyKey, territoryId, sourceId: null, out resolution);

    /// <summary>按 (scriptKey, dutyKey?, territoryId, sourceId?) 惰性解析流程脚本条目。</summary>
    public bool TryResolveFlowScript(string scriptKey, string? dutyKey, uint territoryId, string? sourceId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(dutyKey ?? scriptKey ?? string.Empty, ContentPackRoles.FlowScript, scriptKey, "unresolved");
        if (string.IsNullOrWhiteSpace(scriptKey))
            return false;

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureDutyIndexesMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.FlowScript)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                && (string.IsNullOrWhiteSpace(dutyKey) || string.Equals(d.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                && (territoryId == 0u || d.TerritoryId is null or 0u || d.TerritoryId == territoryId));

            EnsureBucketsMatchingCore(b =>
                ContainsIgnoreCase(b.Roles, ContentPackRoles.FlowScript)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(b.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                && (b.ScriptKeys.Count == 0 || ContainsIgnoreCase(b.ScriptKeys, scriptKey))
                && (string.IsNullOrWhiteSpace(dutyKey) || ContainsIgnoreCase(b.DutyKeys, dutyKey))
                && (territoryId == 0u || b.TerritoryIds.Count == 0 || b.TerritoryIds.Contains(territoryId)));

            matches = FilterBySourceId(_flowScriptsByKey.TryGetValue(scriptKey, out var list) ? list : null, sourceId);
            matches.RemoveAll(e =>
                !string.IsNullOrWhiteSpace(dutyKey) && !string.Equals(e.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase)
                || territoryId != 0u && e.TerritoryId is > 0 && e.TerritoryId != territoryId);
        }

        return FinalizeSingleMatch(matches, matches.Count == 1 ? matches[0].DutyKey : (dutyKey ?? scriptKey), ContentPackRoles.FlowScript, scriptKey, out resolution);
    }

    /// <summary>解析多文件条目（<c>encounterScript</c>、<c>overworldScript</c> 编译组或 <c>jobAxis</c> 折叠阶段脚本）的全部文件绝对路径并逐文件复核路径、重解析点与 SHA-256。</summary>
    public bool TryResolveEntryFiles(ContentPackEntry entry, out IReadOnlyList<string> absoluteFiles)
    {
        absoluteFiles = [];
        if (entry.Role is not (ContentPackRoles.EncounterScript or ContentPackRoles.OverworldScript or ContentPackRoles.JobAxis)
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

    private bool FinalizeSingleMatch(
        List<ContentPackEntry> matches,
        string dutyKey,
        string role,
        string? variant,
        out ContentPackResolution resolution)
    {
        if (matches.Count > 1)
        {
            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "ambiguous-sources");
            return false;
        }

        if (matches.Count == 1)
        {
            var entry = matches[0];
            if (entry.Role == ContentPackRoles.OverworldScript)
            {
                if (string.Equals(entry.OverworldCategory, "removed", StringComparison.OrdinalIgnoreCase)
                    || IsRemovedOverworldDutyKey(entry.DutyKey))
                {
                    resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "overworld-removed");
                    return false;
                }

                if (!string.Equals(entry.PackId, "_official", StringComparison.Ordinal))
                {
                    resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "overworld-official-only");
                    return false;
                }
            }
            if (TryValidateEntry(entry, out var absolutePath, out var invalidReason))
            {
                resolution = new ContentPackResolution(
                    ContentPackResolutionKind.Pack,
                    entry.DutyKey,
                    entry.Role,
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

            resolution = ContentPackResolution.NotFound(entry.DutyKey, entry.Role, entry.Variant, $"pack-entry-invalid:{invalidReason}");
            return false;
        }

        resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "not-found");
        return false;
    }

    private static List<ContentPackEntry> FilterBySourceId(List<ContentPackEntry>? source, string? sourceId)
    {
        if (source is null || source.Count == 0)
            return [];
        if (string.IsNullOrWhiteSpace(sourceId))
            return [.. source];

        var filtered = new List<ContentPackEntry>(source.Count);
        for (var i = 0; i < source.Count; i++)
        {
            if (string.Equals(source[i].SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                filtered.Add(source[i]);
        }

        return filtered;
    }

    private List<(ContentPackEntry Axis, ContentPackFile File)>? FindFoldedJobScriptMatchesCore(string normalized)
    {
        List<(ContentPackEntry Axis, ContentPackFile File)>? matches = null;
        if (_foldedJobScriptsByPath.TryGetValue(normalized, out var byFull))
            matches = new List<(ContentPackEntry, ContentPackFile)>(byFull);

        if (_foldedJobScriptsByDutyRelPath.TryGetValue(normalized, out var byDutyRel))
        {
            if (matches is null)
            {
                matches = new List<(ContentPackEntry, ContentPackFile)>(byDutyRel);
            }
            else
            {
                foreach (var pair in byDutyRel)
                {
                    if (!matches.Contains(pair))
                        matches.Add(pair);
                }
            }
        }

        if (matches is null && _foldedJobScriptsAll.Count > 0)
        {
            var suffix = "/" + normalized;
            for (var i = 0; i < _foldedJobScriptsAll.Count; i++)
            {
                var pair = _foldedJobScriptsAll[i];
                if (pair.File.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    matches ??= [];
                    matches.Add(pair);
                }
            }
        }

        return matches;
    }

    private static void TryExtractJobScriptHints(string normalizedPath, out string? dutyKey, out string? acrId)
    {
        dutyKey = null;
        acrId = null;
        var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            if (!string.Equals(segments[i], "jobs", StringComparison.OrdinalIgnoreCase))
                continue;

            if (i + 1 < segments.Length - 1)
                acrId = segments[i + 1];
            if (i >= 2 && string.Equals(segments[i - 1], "timeline", StringComparison.OrdinalIgnoreCase))
                dutyKey = segments[i - 2];
            return;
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
        for (var i = 0; i < _pendingDutyIndexes.Count; i++)
        {
            var duty = _pendingDutyIndexes[i];
            if (!duty.IsLoaded && !TryMaterializeDutyIndexCore(duty))
                continue;
            for (var j = 0; j < duty.JobShards.Count; j++)
            {
                if (!duty.JobShards[j].IsLoaded)
                    TryMaterializeJobShardCore(duty.JobShards[j]);
            }
        }

        for (var i = 0; i < _pendingBuckets.Count; i++)
        {
            if (!_pendingBuckets[i].IsLoaded)
                TryMaterializeBucketCore(_pendingBuckets[i]);
        }
    }

    private bool EnsureLoadedForRoleCore(string role)
    {
        if (string.Equals(role, ContentPackRoles.Static, StringComparison.OrdinalIgnoreCase))
            return false;

        if (string.Equals(role, ContentPackRoles.JobAxis, StringComparison.OrdinalIgnoreCase))
        {
            return EnsureJobShardsMatchingCore(
                dutyPredicate: d => ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis),
                acrIdFilter: null);
        }

        var loadedAny = EnsureDutyIndexesMatchingCore(d => ContainsIgnoreCase(d.Roles, role));
        if (EnsureBucketsMatchingCore(b => ContainsIgnoreCase(b.Roles, role)))
            loadedAny = true;
        return loadedAny;
    }

    private bool EnsureLoadedForDutyAndRoleCore(string dutyKey, string role, string? variant, string? sourceId)
    {
        if (string.Equals(role, ContentPackRoles.Static, StringComparison.OrdinalIgnoreCase))
            return false;

        if (string.Equals(role, ContentPackRoles.JobAxis, StringComparison.OrdinalIgnoreCase))
        {
            return EnsureJobShardsMatchingCore(
                dutyPredicate: d =>
                    ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                    && string.Equals(d.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase)),
                acrIdFilter: variant);
        }

        var loadedAny = EnsureDutyIndexesMatchingCore(d =>
            ContainsIgnoreCase(d.Roles, role)
            && string.Equals(d.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase)));

        if (EnsureBucketsMatchingCore(b =>
                ContainsIgnoreCase(b.Roles, role)
                && ContainsIgnoreCase(b.DutyKeys, dutyKey)
                && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(b.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))))
        {
            loadedAny = true;
        }

        return loadedAny;
    }

    private bool EnsureDutyIndexesMatchingCore(Func<ContentPackDutyIndexDescriptor, bool> predicate)
    {
        var loadedAny = false;
        for (var i = 0; i < _pendingDutyIndexes.Count; i++)
        {
            var pending = _pendingDutyIndexes[i];
            if (pending.IsLoaded || !predicate(pending.Descriptor))
                continue;
            if (TryMaterializeDutyIndexCore(pending))
                loadedAny = true;
        }

        return loadedAny;
    }

    private bool EnsureBucketsMatchingCore(Func<ContentPackBucketDescriptor, bool> predicate)
    {
        var loadedAny = false;
        for (var i = 0; i < _pendingBuckets.Count; i++)
        {
            var pending = _pendingBuckets[i];
            if (pending.IsLoaded || !predicate(pending.Descriptor))
                continue;
            if (TryMaterializeBucketCore(pending))
                loadedAny = true;
        }

        return loadedAny;
    }

    private bool EnsureJobShardsMatchingCore(
        Func<ContentPackDutyIndexDescriptor, bool> dutyPredicate,
        string? acrIdFilter)
    {
        var loadedAny = false;
        var hasAcrFilter = !string.IsNullOrWhiteSpace(acrIdFilter);
        for (var i = 0; i < _pendingDutyIndexes.Count; i++)
        {
            var duty = _pendingDutyIndexes[i];
            if (!dutyPredicate(duty.Descriptor))
                continue;

            if (!duty.IsLoaded)
            {
                if (!TryMaterializeDutyIndexCore(duty))
                    continue;
                loadedAny = true;
            }

            for (var j = 0; j < duty.JobShards.Count; j++)
            {
                var jobShard = duty.JobShards[j];
                if (jobShard.IsLoaded)
                    continue;
                if (hasAcrFilter && !string.Equals(jobShard.Descriptor.AcrId, acrIdFilter, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (TryMaterializeJobShardCore(jobShard))
                    loadedAny = true;
            }
        }

        return loadedAny;
    }

    private bool TryMaterializeDutyIndexCore(PendingDutyIndex pending)
    {
        if (!ContentPackValidator.TryLoadAndValidateDutyIndex(
                pending.PackDirectory,
                pending.Roots,
                pending.Descriptor,
                pending.OverworldKeys,
                verifyFiles: false,
                out var dutyEntries,
                out var jobShards,
                out _))
        {
            return false;
        }

        AcceptEntriesCore(dutyEntries);
        for (var i = 0; i < dutyEntries.Count; i++)
        {
            if (dutyEntries[i].Role == ContentPackRoles.EncounterAxis)
            {
                pending.LoadedEncounterAxis = dutyEntries[i];
                break;
            }
        }

        pending.JobShards.Clear();
        for (var i = 0; i < jobShards.Count; i++)
            pending.JobShards.Add(new PendingJobShard(jobShards[i], pending));

        pending.IsLoaded = true;
        _loadedDutyIndexCount++;
        return true;
    }

    private bool TryMaterializeBucketCore(PendingBucketIndex pending)
    {
        if (!ContentPackValidator.TryLoadAndValidateBucketIndex(
                pending.PackDirectory,
                pending.Roots,
                pending.Descriptor,
                pending.OverworldKeys,
                verifyFiles: false,
                out var bucketEntries,
                out _))
        {
            return false;
        }

        AcceptEntriesCore(bucketEntries);
        pending.IsLoaded = true;
        _loadedBucketCount++;
        return true;
    }

    private bool TryMaterializeJobShardCore(PendingJobShard pending)
    {
        var duty = pending.ParentDuty;
        if (!ContentPackValidator.TryLoadAndValidateJobShard(
                duty.PackDirectory,
                duty.Roots,
                pending.Descriptor,
                duty.OverworldKeys,
                duty.LoadedEncounterAxis,
                verifyFiles: false,
                out var jobEntries,
                out _))
        {
            return false;
        }

        AcceptEntriesCore(jobEntries);
        pending.IsLoaded = true;
        _loadedJobShardCount++;
        return true;
    }

    private void AcceptEntriesCore(List<ContentPackEntry> incoming)
    {
        var accepted = new List<ContentPackEntry>(incoming.Count);
        for (var i = 0; i < incoming.Count; i++)
        {
            var entry = incoming[i];
            if (_loadedIdentityKeys.Add(IdentityKey(entry)))
                accepted.Add(entry);
        }

        if (accepted.Count > 0)
        {
            _entries.AddRange(accepted);
            BuildIndexes(accepted);
            _sortedEntriesSnapshot = null;
        }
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

        if (entry.Role is ContentPackRoles.EncounterScript or ContentPackRoles.OverworldScript)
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

    private bool TryValidateFoldedFile(ContentPackEntry axisEntry, ContentPackFile scriptFile, out string absolutePath, out string reason)
    {
        absolutePath = string.Empty;
        reason = "unknown";
        if (!_rootsByPackId.TryGetValue(axisEntry.PackId, out var roots) || !roots.TryGetRoot(axisEntry.RootAlias, out var rootDirectory))
        {
            reason = "root-not-configured";
            return false;
        }

        if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, scriptFile.Path, out var fullPath, out var pathCode, out _))
        {
            reason = pathCode;
            return false;
        }

        if (!File.Exists(fullPath))
        {
            reason = "FILE_NOT_FOUND";
            return false;
        }

        if (!string.Equals(ContentPackPathPolicy.Sha256File(fullPath), scriptFile.Sha256, StringComparison.Ordinal))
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
        const string DutiesPrefix = "duties/";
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

                    for (var i = 0; i < entry.Files.Count; i++)
                    {
                        var file = entry.Files[i];
                        if (string.IsNullOrWhiteSpace(file.Path))
                            continue;
                        var pair = (entry, file);
                        _foldedJobScriptsAll.Add(pair);
                        AddToBucket(_foldedJobScriptsByPath, file.Path, pair);
                        if (file.Path.StartsWith(DutiesPrefix, StringComparison.OrdinalIgnoreCase))
                            AddToBucket(_foldedJobScriptsByDutyRelPath, file.Path[DutiesPrefix.Length..], pair);
                    }
                    break;
                }
                case ContentPackRoles.Flow:
                {
                    if (entry.TerritoryId is { } tid && tid != 0u)
                        AddToBucket(_flowsByTerritory, tid, entry);
                    if (entry.CfcId is { } cfcId && cfcId != 0u)
                        AddToBucket(_flowsByConditionId, cfcId, entry);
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
            }
        }
    }

    private static string StemOf(string path)
    {
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        return name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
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

    private static void AddToBucket<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey key, TValue value)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        list.Add(value);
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
