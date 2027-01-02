using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowService
{
    private IReadOnlyList<DutyFlowSourceGroup> _sourceGroups = [];
    private readonly List<DutyFlowCandidateEvaluation> _candidateEvalScratch = [];
    private readonly List<DutyFlowCandidateSpec> _candidateSpecScratch = [];
    private string? _lastBoundScriptRoot;
    private uint _lastBoundSelectedTerritoryId;
    private string _lastBoundSelectedSourceId = string.Empty;

    /// <summary>多来源分组目录版本号（每次分组快照更新时单调递增，供 UI 零分配缓存失效判定）。</summary>
    public int SourceCatalogVersion { get; private set; }

    /// <summary>当前活跃或已选流程文档是否显式声明 <c>requiresDirectTeleport</c>。</summary>
    public bool ActiveDocumentRequiresDirectTeleport =>
        (_flowEngine.ActiveDocument ?? _cycle.SelectedDocument)?.RequiresDirectTeleport == true;

    /// <summary>当前活跃流程文档是否旁路自动高空拉取亲信 NPC（显式声明直接传送或自带高空/集合等待节点）。</summary>
    public bool IsSetPosPullNpcBypassedByDocument =>
        _flowEngine.IsSetPosPullNpcBypassedByDocument
        || _cycle.SelectedDocument?.RequiresDirectTeleport == true;

    /// <summary>返回当前已缓存的全部配置来源分组（首项固定为内置官方分组，随后为第三方仓库、内容包与自定义目录分组）。</summary>
    public IReadOnlyList<DutyFlowSourceGroup> GetSourceGroups()
    {
        PumpPendingPreviewFlows();
        return _sourceGroups;
    }

    /// <summary>按来源标识与地图 ID 查找指定来源下的流程文档（<paramref name="sourceId"/> 为空时回退到默认合并预览目录）。</summary>
    public DutyFlowDocument? TryGetFlowFromSource(string? sourceId, uint territoryId)
        => TryGetFlowFromSource(sourceId, territoryId, dutyKey: null, conditionId: 0u);

    /// <summary>按来源标识与副本标识（TerritoryId / DutyKey / ConditionId）查找流程文档。</summary>
    public DutyFlowDocument? TryGetFlowFromSource(
        string? sourceId,
        uint territoryId,
        string? dutyKey,
        uint conditionId = 0u)
    {
        PumpPendingPreviewFlows();
        if (!string.IsNullOrWhiteSpace(sourceId))
        {
            var trimmedSource = sourceId.Trim();
            for (var i = 0; i < _sourceGroups.Count; i++)
            {
                var group = _sourceGroups[i];
                if (!string.Equals(group.SourceId, trimmedSource, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (territoryId != 0u && group.TryGetFlow(territoryId, out var byTerr))
                    return byTerr;
                if (!string.IsNullOrWhiteSpace(dutyKey) && group.TryGetFlowByDutyKey(dutyKey, out var byKey))
                    return byKey;
                if (conditionId != 0u && group.TryGetFlowByConditionId(conditionId, out var byCfc))
                    return byCfc;
                return null;
            }

            return null;
        }

        if (territoryId != 0u && _previewCatalog.TryGetByTerritory(territoryId, out var mergedByTerr))
            return mergedByTerr;
        if (!string.IsNullOrWhiteSpace(dutyKey) && _previewCatalog.TryGetByDutyKey(dutyKey, out var mergedByKey))
            return mergedByKey;
        if (conditionId != 0u && _previewCatalog.TryGetByConditionId(conditionId, out var mergedByCfc))
            return mergedByCfc;
        return null;
    }

    /// <summary>读取指定副本的需求装等（<c>ContentFinderCondition.ItemLevelRequired</c>）。</summary>
    public int GetDutyItemLevelRequired(uint contentFinderConditionId) =>
        _dutyControl.GetDutyItemLevelRequired(contentFinderConditionId);

    /// <summary>
    /// 使用当前实时玩家等级、平均装等、宿主能力与副本解锁状态评估自动升级候选列表。
    /// 返回与 <see cref="DutyCycleOrchestrator"/> 完全同源的只读评估快照，供 UI 直接渲染徽标与高亮。
    /// </summary>
    public IReadOnlyList<DutyFlowCandidateEvaluation> EvaluateAutoLevelCandidates(
        DutyRunPlan plan,
        out int playerLevel,
        out int playerItemLevel)
    {
        ArgumentNullException.ThrowIfNull(plan);
        PumpPendingPreviewFlows();

        var liveLevel = ResolveLivePlayerLevel();
        playerLevel = liveLevel;
        playerItemLevel = _dutyControl.ReadAverageItemLevel();

        _candidateSpecScratch.Clear();
        for (var i = 0; i < plan.AutoLevelCandidates.Count; i++)
        {
            var c = plan.AutoLevelCandidates[i];
            if (c is not null)
                _candidateSpecScratch.Add(c.ToSpec());
        }

        var caps = _flowPort?.Capabilities ?? _flowEngine.HostCapabilities;
        DutyFlowCandidateEvaluator.EvaluateCandidates(
            _candidateSpecScratch,
            ResolveCandidateFlowFromSources,
            plan.EntryMode,
            liveLevel,
            playerItemLevel,
            CurrentLevelTarget(plan),
            caps,
            _dutyControl.GetDutyItemLevelRequired,
            _dutyControl.IsDutyUnlocked,
            _candidateEvalScratch);

        return _candidateEvalScratch;
    }

    /// <summary>读取当前实时玩家等级与平均装等（零分配，供副本流程主卡片状态徽章展示）。</summary>
    public void ReadLivePlayerStats(out int playerLevel, out int playerItemLevel)
    {
        playerLevel = ResolveLivePlayerLevel();
        playerItemLevel = _dutyControl.ReadAverageItemLevel();
    }

    /// <summary>
    /// 预览自动升级模式当前将匹配的下一个副本（零磁盘 I/O）：
    /// 若用户配置了自定义候选列表则直接复用候选评估；否则按当前预览目录的等级、装等、入口模式与练级迷宫过滤匹配最高可用副本。
    /// </summary>
    public DutyFlowDocument? PreviewAutoLevelNextMatch(
        DutyRunPlan plan,
        out int playerLevel,
        out int playerItemLevel,
        out string matchedSourceId,
        out bool reachedLevelCap,
        out bool blockedByDirectTeleport)
    {
        ArgumentNullException.ThrowIfNull(plan);
        PumpPendingPreviewFlows();

        playerLevel = ResolveLivePlayerLevel();
        playerItemLevel = _dutyControl.ReadAverageItemLevel();
        matchedSourceId = string.Empty;
        blockedByDirectTeleport = false;

        var effectiveTarget = CurrentLevelTarget(plan);
        reachedLevelCap = playerLevel > 0 && playerLevel >= effectiveTarget;
        if (reachedLevelCap)
            return null;

        if (plan.AutoLevelCandidates.Count > 0)
        {
            var evals = EvaluateAutoLevelCandidates(plan, out playerLevel, out playerItemLevel);
            var hasBlockedBySetPos = false;
            for (var i = 0; i < evals.Count; i++)
            {
                if (evals[i].IsSelected)
                {
                    matchedSourceId = evals[i].Spec.SourceId;
                    return evals[i].Document;
                }

                if (evals[i].BlockReason == DutyFlowCandidateBlockReason.DirectTeleportRequired)
                    hasBlockedBySetPos = true;
            }

            blockedByDirectTeleport = hasBlockedBySetPos;
            return null;
        }

        if (playerLevel <= 0)
            return null;

        var caps = _flowPort?.Capabilities ?? _flowEngine.HostCapabilities;
        var canDirectTeleport = caps.HasFlag(DutyFlowCapabilities.DirectTeleport);
        var all = _previewCatalog.Documents;
        DutyFlowDocument? best = null;
        var sawBlockedBySetPos = false;

        for (var i = 0; i < all.Count; i++)
        {
            var doc = all[i];
            if (playerLevel < doc.MinLevel || !DutyFlowExpansionCatalog.SupportsMode(doc, plan.EntryMode))
                continue;

            var cfcId = doc.ContentFinderConditionId;
            var isLeveling = (doc.TerritoryId == 1048u && cfcId == 830u)
                || (doc.MinLevel is not (>= 50 and < 67) && (_cyclePort?.IsLevelingDungeon(cfcId) ?? true));
            if (!isLeveling)
                continue;

            if (playerItemLevel > 0 && cfcId != 0u && _dutyControl.GetDutyItemLevelRequired(cfcId) > playerItemLevel)
                continue;

            if (doc.RequiresDirectTeleport && !canDirectTeleport)
            {
                sawBlockedBySetPos = true;
                continue;
            }

            if (best is null
                || doc.MinLevel > best.MinLevel
                || (doc.MinLevel == best.MinLevel && doc.TerritoryId > best.TerritoryId)
                || (doc.MinLevel == best.MinLevel && doc.TerritoryId == best.TerritoryId && doc.ContentFinderConditionId > best.ContentFinderConditionId))
            {
                best = doc;
            }
        }

        if (best is null)
            blockedByDirectTeleport = sawBlockedBySetPos;

        return best;
    }

    private byte ResolveLivePlayerLevel()
    {
        if (_objectTable?.LocalPlayer is { Level: > 0 } localPlayer)
            return localPlayer.Level;

        return _hasWorldState ? _lastWorldState.PlayerLevel : (byte)0;
    }

    private DutyFlowDocument? ResolveCandidateFlowFromSources(DutyFlowCandidateSpec spec)
    {
        var doc = TryGetFlowFromSource(spec.SourceId, spec.TerritoryId, spec.DutyKey, spec.ContentFinderConditionId);
        if (doc is not null)
            return doc;

        // 仅在未指定来源或源快照尚未物化时回退运行时目录。
        if (string.IsNullOrWhiteSpace(spec.SourceId))
        {
            if (spec.TerritoryId != 0u && _catalog.TryGetByTerritory(spec.TerritoryId, out var byTerr))
                return byTerr;
            if (!string.IsNullOrWhiteSpace(spec.DutyKey) && _catalog.TryGetByDutyKey(spec.DutyKey, out var byKey))
                return byKey;
            if (spec.ContentFinderConditionId != 0u && _catalog.TryGetByConditionId(spec.ContentFinderConditionId, out var byCfc))
                return byCfc;
        }

        return null;
    }

    private void UpdateSourceGroups(IReadOnlyList<DutyFlowSourceGroup> groups)
    {
        _sourceGroups = groups;
        SourceCatalogVersion++;
    }

    private List<DutyFlowSourceBuildSpec> BuildExtraSourceSpecs(
        string customFlowsDir,
        string customDutiesDir)
    {
        var specs = new List<DutyFlowSourceBuildSpec>();

        // 1. 显式自定义目录覆盖作为独立「自定义」分组。
        if (!string.IsNullOrWhiteSpace(customFlowsDir) || !string.IsNullOrWhiteSpace(customDutiesDir))
        {
            var customRoot = !string.IsNullOrWhiteSpace(customFlowsDir) ? customFlowsDir : customDutiesDir;
            if (Directory.Exists(customRoot))
            {
                var customFiles = new List<(string FilePath, string? ScriptRoot)>();
                try
                {
                    foreach (var file in Directory.EnumerateFiles(customRoot, "*.json", SearchOption.AllDirectories))
                    {
                        if (DutyFlowCatalog.IsFlowFilePath(file) && !IsInCacheDirectory(customRoot, file))
                            customFiles.Add((Path.GetFullPath(file), Path.GetFullPath(customRoot)));
                    }
                    customFiles.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.FilePath, b.FilePath));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    CoreLogger.Warning($"DutyFlow custom source scan failed: {ex.Message}");
                }

                if (customFiles.Count > 0)
                    specs.Add(new DutyFlowSourceBuildSpec(DutyFlowSourceGroup.CustomSourceId, "Custom", DutyFlowSourceKind.Custom, customFiles));
            }
        }

        // 2. 已启用的第三方配置仓库包：同源（同一 SourceUrl）合并为一个分组（例如同一仓库下的多个资料片包合并为单标签页）；
        //    无 SourceUrl 的手动落盘包按 pkg:<packageId> 独立分组。
        if (_repositoryService is not null)
        {
            var configuredLabelsByUrl = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var configuredSources = _configuration.DutyFlow.RepositorySources;
            if (configuredSources is not null)
            {
                for (var i = 0; i < configuredSources.Count; i++)
                {
                    var entry = configuredSources[i];
                    if (entry is not null && !string.IsNullOrWhiteSpace(entry.Url) && !string.IsNullOrWhiteSpace(entry.Label))
                        configuredLabelsByUrl[entry.Url.Trim()] = entry.Label.Trim();
                }
            }

            var snapshot = _repositoryService.Snapshot;
            var sourceLabelByUrl = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < snapshot.Sources.Count; i++)
            {
                var src = snapshot.Sources[i];
                configuredLabelsByUrl.TryGetValue(src.Url.Trim(), out var userLabel);
                sourceLabelByUrl[src.Url] = RepositoryDisplayNameResolver.Resolve(
                    customLabel: userLabel,
                    manifestName: src.Manifest?.Name,
                    url: src.Url);
            }

            var packages = _repositoryService.GetEnabledInstalledPackages();
            var groupedByKey = new Dictionary<string, (string DisplayName, List<(string FilePath, string? ScriptRoot)> Files)>(StringComparer.OrdinalIgnoreCase);
            var groupOrder = new List<string>();

            for (var i = 0; i < packages.Count; i++)
            {
                var pkg = packages[i];
                if (pkg.Flows.Count == 0)
                    continue;

                string groupId;
                string displayName;
                if (pkg.ManagedByRepository && !string.IsNullOrWhiteSpace(pkg.SourceUrl))
                {
                    var normalizedUrl = pkg.SourceUrl.Trim();
                    groupId = $"repo:{normalizedUrl}";
                    displayName = sourceLabelByUrl.TryGetValue(normalizedUrl, out var knownLabel)
                        ? knownLabel
                        : RepositoryDisplayNameResolver.Resolve(
                            customLabel: null,
                            manifestName: null,
                            url: normalizedUrl,
                            fallback: pkg.DisplayName);
                }
                else
                {
                    groupId = $"pkg:{pkg.PackageId}";
                    displayName = string.IsNullOrWhiteSpace(pkg.DisplayName) ? pkg.PackageId : pkg.DisplayName.Trim();
                }

                if (!groupedByKey.TryGetValue(groupId, out var bucket))
                {
                    bucket = (displayName, []);
                    groupedByKey[groupId] = bucket;
                    groupOrder.Add(groupId);
                }

                for (var j = 0; j < pkg.Flows.Count; j++)
                {
                    if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, pkg.Flows[j].RelativePath, out var fullPath)
                        && File.Exists(fullPath))
                    {
                        bucket.Files.Add((Path.GetFullPath(fullPath), Path.GetFullPath(pkg.PackageDirectory)));
                    }
                }
            }

            for (var i = 0; i < groupOrder.Count; i++)
            {
                var gid = groupOrder[i];
                var (name, files) = groupedByKey[gid];
                if (files.Count > 0)
                    specs.Add(new DutyFlowSourceBuildSpec(gid, name, DutyFlowSourceKind.Repository, files));
            }
        }

        // 3. 当前角色已授权的非官方内容包（Packs/local 或第三方受管包）。
        if (_contentPackRuntime is not null)
        {
            var overlayFlows = _contentPackRuntime.Current.FlowEntries;
            var groupedPacks = new Dictionary<string, List<(string FilePath, string? ScriptRoot)>>(StringComparer.OrdinalIgnoreCase);
            var packOrder = new List<string>();
            for (var i = 0; i < overlayFlows.Count; i++)
            {
                var entry = overlayFlows[i];
                if (entry.IsOfficial || string.IsNullOrWhiteSpace(entry.AbsolutePath) || !File.Exists(entry.AbsolutePath))
                    continue;

                var packId = string.IsNullOrWhiteSpace(entry.PackId) ? "overlay" : entry.PackId.Trim();
                if (!groupedPacks.TryGetValue(packId, out var list))
                {
                    list = [];
                    groupedPacks[packId] = list;
                    packOrder.Add(packId);
                }

                var fullPath = Path.GetFullPath(entry.AbsolutePath);
                var scriptRoot = ResolveDutyRootFromFlowFile(fullPath);
                list.Add((fullPath, scriptRoot));
            }

            for (var i = 0; i < packOrder.Count; i++)
            {
                var pid = packOrder[i];
                var files = groupedPacks[pid];
                if (files.Count > 0)
                    specs.Add(new DutyFlowSourceBuildSpec($"pack:{pid}", pid, DutyFlowSourceKind.ContentPack, files));
            }
        }

        return specs;
    }

    private static string? ResolveDutyRootFromFlowFile(string flowFilePath)
    {
        var dutyDir = Path.GetDirectoryName(flowFilePath);
        if (string.IsNullOrEmpty(dutyDir))
            return null;
        var parentDir = Path.GetDirectoryName(dutyDir);
        return string.IsNullOrEmpty(parentDir) ? dutyDir : parentDir;
    }

    private static List<DutyFlowSourceGroup> BuildSourceGroupsStatic(
        string? officialPackDir,
        string? bundledFlowsDir,
        IReadOnlyList<DutyFlowSourceBuildSpec>? extraSpecs)
    {
        var groups = new List<DutyFlowSourceGroup>();

        // 始终先收集内置官方配置分组（即使配置了 CustomFlowsDirectory，也保留内置分组供双标签对照）。
        var builtInFiles = new List<(string FilePath, string? ScriptRoot)>();
        var officialRootForScripts = !string.IsNullOrWhiteSpace(officialPackDir) && Directory.Exists(officialPackDir)
            ? Path.GetFullPath(officialPackDir)
            : (!string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir)
                ? Path.GetFullPath(bundledFlowsDir)
                : null);

        if (ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver) && !resolver.IsEmpty)
        {
            var flowEntries = resolver.GetEntriesByRole(ContentPackRoles.Flow);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < flowEntries.Count; i++)
            {
                var entry = flowEntries[i];
                if (!resolver.TryResolve(entry.DutyKey, ContentPackRoles.Flow, entry.Variant, sourceId: entry.SourceId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                {
                    continue;
                }

                var fullPath = Path.GetFullPath(resolution.AbsolutePath);
                if (seen.Add(fullPath))
                    builtInFiles.Add((fullPath, officialRootForScripts));
            }
        }
        else if (!string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(bundledFlowsDir, "*.json", SearchOption.AllDirectories))
                {
                    if (DutyFlowCatalog.IsFlowFilePath(file) && !IsInCacheDirectory(bundledFlowsDir, file))
                        builtInFiles.Add((Path.GetFullPath(file), officialRootForScripts));
                }
                builtInFiles.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.FilePath, b.FilePath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                // 内置目录不可读时降级为空。
            }
        }

        groups.Add(ParseSourceGroupStatic(
            DutyFlowSourceGroup.BuiltInSourceId,
            "Built-in",
            DutyFlowSourceKind.BuiltIn,
            builtInFiles));

        if (extraSpecs is not null)
        {
            for (var i = 0; i < extraSpecs.Count; i++)
            {
                var spec = extraSpecs[i];
                var parsed = ParseSourceGroupStatic(spec.SourceId, spec.DisplayName, spec.SourceKind, spec.Files);
                if (parsed.Flows.Count > 0)
                    groups.Add(parsed);
            }
        }

        return groups;
    }

    private static DutyFlowSourceGroup ParseSourceGroupStatic(
        string sourceId,
        string displayName,
        DutyFlowSourceKind sourceKind,
        IReadOnlyList<(string FilePath, string? ScriptRoot)> files)
    {
        var flows = new List<DutyFlowDocument>(files.Count);
        var byTerritory = new Dictionary<uint, DutyFlowDocument>(files.Count);
        var byDutyKey = new Dictionary<string, DutyFlowDocument>(files.Count, StringComparer.OrdinalIgnoreCase);
        var byConditionId = new Dictionary<uint, DutyFlowDocument>(files.Count);
        var filePathByTerritory = new Dictionary<uint, string>(files.Count);
        var scriptRootByTerritory = new Dictionary<uint, string?>(files.Count);

        for (var i = 0; i < files.Count; i++)
        {
            var (filePath, scriptRoot) = files[i];
            if (!File.Exists(filePath))
                continue;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(filePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BoundaryDiagnostics.Record(ex);
                continue;
            }

            if (!DutyFlowCatalog.TryParseAndValidate(filePath, bytes, DutyFlowValidationOptions.Default, out var doc, out _)
                || doc is null)
            {
                continue;
            }

            if (!byTerritory.TryAdd(doc.TerritoryId, doc))
                continue;

            flows.Add(doc);
            if (!string.IsNullOrWhiteSpace(doc.DutyKey))
                byDutyKey.TryAdd(doc.DutyKey, doc);
            if (doc.ContentFinderConditionId != 0u)
                byConditionId.TryAdd(doc.ContentFinderConditionId, doc);
            filePathByTerritory[doc.TerritoryId] = filePath;
            scriptRootByTerritory[doc.TerritoryId] = scriptRoot;
        }

        return new DutyFlowSourceGroup(
            sourceId,
            displayName,
            sourceKind,
            flows,
            byTerritory,
            byDutyKey,
            byConditionId,
            filePathByTerritory,
            scriptRootByTerritory);
    }

    private bool TryResolveFlowFileForPinnedSource(
        string sourceId,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out string filePath,
        out string? scriptRoot)
    {
        filePath = string.Empty;
        scriptRoot = null;
        if (string.IsNullOrWhiteSpace(sourceId))
            return false;

        var trimmed = sourceId.Trim();
        // 1. 优先从已缓存的分组快照 O(1) 定位。
        for (var i = 0; i < _sourceGroups.Count; i++)
        {
            var group = _sourceGroups[i];
            if (!string.Equals(group.SourceId, trimmed, StringComparison.OrdinalIgnoreCase))
                continue;

            uint resolvedTerr = territoryId;
            if (resolvedTerr == 0u && !string.IsNullOrWhiteSpace(dutyKey) && group.TryGetFlowByDutyKey(dutyKey, out var byKey))
                resolvedTerr = byKey.TerritoryId;
            else if (resolvedTerr == 0u && conditionId != 0u && group.TryGetFlowByConditionId(conditionId, out var byCfc))
                resolvedTerr = byCfc.TerritoryId;

            if (resolvedTerr != 0u && group.TryGetFileAndScriptRoot(resolvedTerr, out filePath, out scriptRoot) && File.Exists(filePath))
                return true;
        }

        // 2. 冷启动未加载预览分组时的直接单文件探测（避免因未打开过 UI 导致首轮找不到文件）。
        var (bundledFlowsDir, _) = ResolveFlowsDirectories();
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var validDutyKey = IsValidDutyKeySegment(dutyKey) ? dutyKey!.Trim() : null;

        if (string.Equals(trimmed, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase))
        {
            if (ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver) && !resolver.IsEmpty)
            {
                ContentPackResolution? res = null;
                if (territoryId != 0u && resolver.TryResolveFlowByTerritory(territoryId, out var byT) && byT.Kind == ContentPackResolutionKind.Pack)
                    res = byT;
                else if (validDutyKey is not null && resolver.TryResolve(validDutyKey, ContentPackRoles.Flow, "default", out var byK) && byK.Kind == ContentPackResolutionKind.Pack)
                    res = byK;
                else if (conditionId != 0u && resolver.TryResolveFlowByConditionId(conditionId, out var byC) && byC.Kind == ContentPackResolutionKind.Pack)
                    res = byC;

                if (res is not null && !string.IsNullOrWhiteSpace(res.AbsolutePath) && File.Exists(res.AbsolutePath))
                {
                    filePath = Path.GetFullPath(res.AbsolutePath);
                    scriptRoot = !string.IsNullOrWhiteSpace(officialPackDir) && Directory.Exists(officialPackDir)
                        ? Path.GetFullPath(officialPackDir)
                        : bundledFlowsDir;
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir))
            {
                if (TryProbeDirectFlowFile(bundledFlowsDir, territoryId, validDutyKey, includeDutiesSubdir: true, out var direct)
                    || TryFindMatchingFlowInDirectory(bundledFlowsDir, territoryId, validDutyKey, conditionId, out direct))
                {
                    filePath = Path.GetFullPath(direct);
                    scriptRoot = Path.GetFullPath(bundledFlowsDir);
                    return true;
                }
            }

            return false;
        }

        if (string.Equals(trimmed, DutyFlowSourceGroup.CustomSourceId, StringComparison.OrdinalIgnoreCase))
        {
            var customRoot = !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory)
                ? _configuration.DutyFlow.CustomFlowsDirectory.Trim()
                : _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(customRoot) && Directory.Exists(customRoot))
            {
                if (TryProbeDirectFlowFile(customRoot, territoryId, validDutyKey, includeDutiesSubdir: true, out var direct)
                    || TryFindMatchingFlowInDirectory(customRoot, territoryId, validDutyKey, conditionId, out direct))
                {
                    filePath = Path.GetFullPath(direct);
                    scriptRoot = Path.GetFullPath(customRoot);
                    return true;
                }
            }

            return false;
        }

        if (_repositoryService is not null
            && (trimmed.StartsWith("repo:", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase)))
        {
            var packages = _repositoryService.GetEnabledInstalledPackages();
            for (var i = 0; i < packages.Count; i++)
            {
                var pkg = packages[i];
                var matchesGroup = trimmed.StartsWith("repo:", StringComparison.OrdinalIgnoreCase)
                    ? pkg.ManagedByRepository
                        && !string.IsNullOrWhiteSpace(pkg.SourceUrl)
                        && string.Equals(pkg.SourceUrl.Trim(), trimmed[5..], StringComparison.OrdinalIgnoreCase)
                    : string.Equals(pkg.PackageId, trimmed[4..], StringComparison.OrdinalIgnoreCase);
                if (!matchesGroup)
                    continue;

                for (var j = 0; j < pkg.Flows.Count; j++)
                {
                    var flow = pkg.Flows[j];
                    var matchesDuty = (territoryId != 0u && flow.TerritoryId == territoryId)
                        || (validDutyKey is not null && string.Equals(flow.DutyKey, validDutyKey, StringComparison.OrdinalIgnoreCase))
                        || (conditionId != 0u && flow.ConditionId == conditionId);
                    if (!matchesDuty)
                        continue;

                    if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, flow.RelativePath, out var resolved)
                        && File.Exists(resolved))
                    {
                        filePath = Path.GetFullPath(resolved);
                        scriptRoot = Path.GetFullPath(pkg.PackageDirectory);
                        return true;
                    }
                }
            }

            return false;
        }

        if (_contentPackRuntime is not null && trimmed.StartsWith("pack:", StringComparison.OrdinalIgnoreCase))
        {
            var targetPackId = trimmed[5..];
            var overlayFlows = _contentPackRuntime.Current.FlowEntries;
            for (var i = 0; i < overlayFlows.Count; i++)
            {
                var entry = overlayFlows[i];
                if (entry.IsOfficial || string.IsNullOrWhiteSpace(entry.AbsolutePath) || !File.Exists(entry.AbsolutePath))
                    continue;
                var packId = string.IsNullOrWhiteSpace(entry.PackId) ? "overlay" : entry.PackId.Trim();
                if (!string.Equals(packId, targetPackId, StringComparison.OrdinalIgnoreCase))
                    continue;

                var matchesDuty = (territoryId != 0u && entry.TerritoryId == territoryId)
                    || (validDutyKey is not null && string.Equals(entry.DutyKey, validDutyKey, StringComparison.OrdinalIgnoreCase))
                    || (conditionId != 0u && entry.CfcId == conditionId);
                if (matchesDuty)
                {
                    filePath = Path.GetFullPath(entry.AbsolutePath);
                    scriptRoot = ResolveDutyRootFromFlowFile(filePath);
                    return true;
                }
            }
        }

        return false;
    }

    private string? ResolvePinnedSourceIdForTerritory(DutyRunPlan runPlan, uint territoryId, bool preferActiveCycle = true)
    {
        if (preferActiveCycle && _running)
        {
            if (!string.IsNullOrWhiteSpace(_cycle.SelectedSourceId)
                && (territoryId == 0u || _cycle.SelectedDocument is null || _cycle.SelectedDocument.TerritoryId == territoryId))
            {
                return _cycle.SelectedSourceId.Trim();
            }

            if (!string.IsNullOrWhiteSpace(_lastBoundSelectedSourceId)
                && (territoryId == 0u || _lastBoundSelectedTerritoryId == 0u || _lastBoundSelectedTerritoryId == territoryId))
            {
                return _lastBoundSelectedSourceId.Trim();
            }
        }

        if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty
            && !string.IsNullOrWhiteSpace(runPlan.TargetSourceId)
            && (territoryId == 0u || runPlan.TargetTerritoryId == 0u || runPlan.TargetTerritoryId == territoryId))
        {
            return runPlan.TargetSourceId.Trim();
        }

        if (runPlan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates
            && runPlan.AutoLevelCandidates.Count > 0
            && territoryId != 0u)
        {
            for (var i = 0; i < runPlan.AutoLevelCandidates.Count; i++)
            {
                var cand = runPlan.AutoLevelCandidates[i];
                if (cand.TerritoryId == territoryId && !string.IsNullOrWhiteSpace(cand.SourceId))
                    return cand.SourceId.Trim();
            }
        }

        return null;
    }

    private bool TryResolvePreferredSingleFlowSource(
        string? pinnedSourceId,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out ResolvedFlowSource source,
        out string? scriptRoot)
    {
        if (!string.IsNullOrWhiteSpace(pinnedSourceId)
            && TryResolveFlowFileForPinnedSource(
                pinnedSourceId,
                territoryId,
                dutyKey,
                conditionId,
                out var pinnedPath,
                out scriptRoot))
        {
            source = new ResolvedFlowSource(pinnedPath, DutyFlowCatalog.UserPriority);
            return true;
        }

        scriptRoot = null;
        return TryResolveCurrentSingleFlowSource(territoryId, dutyKey, conditionId, out source);
    }

    private void SyncSelectedSourceExecutionBinding()
    {
        var selectedDoc = _cycle.SelectedDocument;
        var selectedSourceId = _cycle.SelectedSourceId;
        var selectedTerr = selectedDoc?.TerritoryId ?? 0u;
        if (selectedTerr == _lastBoundSelectedTerritoryId
            && string.Equals(selectedSourceId, _lastBoundSelectedSourceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _lastBoundSelectedTerritoryId = selectedTerr;
        _lastBoundSelectedSourceId = selectedSourceId;

        if (selectedDoc is null)
        {
            ApplyScriptRootOverride(null);
            return;
        }

        if (string.IsNullOrWhiteSpace(selectedSourceId))
        {
            ApplyScriptRootOverride(null);
            return;
        }

        if (TryResolveFlowFileForPinnedSource(
                selectedSourceId,
                selectedDoc.TerritoryId,
                selectedDoc.DutyKey,
                selectedDoc.ContentFinderConditionId,
                out var pinnedFilePath,
                out var pinnedScriptRoot))
        {
            _catalog.TryUpsertFile(
                pinnedFilePath,
                DutyFlowCatalog.UserPriority,
                out _,
                out _,
                keepLastValidOnError: true,
                replaceDifferentPath: true);
            ApplyScriptRootOverride(pinnedScriptRoot);
        }
        else
        {
            ApplyScriptRootOverride(null);
        }
    }

    private void ApplyScriptRootOverride(string? scriptRoot)
    {
        if (string.Equals(_lastBoundScriptRoot, scriptRoot, StringComparison.OrdinalIgnoreCase))
            return;

        _lastBoundScriptRoot = scriptRoot;
        _scriptHost?.SetActiveScriptRootOverride(scriptRoot);
    }
}
