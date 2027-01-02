using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程目录协调器：集中负责流程目录加载、Pack v2 单区惰性探测、后台异步预览加载、
/// 热重载协调与固定来源绑定（<see cref="PinnedSourceBinding"/>）所有权管理。
/// </summary>
internal sealed class DutyFlowCatalogCoordinator : IDisposable
{
    /// <summary>当前运行周期内已绑定的来源标识与对应地图。</summary>
    internal readonly record struct PinnedSourceBinding(uint TerritoryId, string SourceId, string? ScriptRoot);

    internal readonly record struct ResolvedFlowSource(string FilePath, int Priority);

    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly DutyFlowCatalog _catalog;
    private readonly DutyFlowScriptHost? _scriptHost;
    private readonly DutyFlowRepositoryService? _repositoryService;
    private readonly IContentPackRuntime? _contentPackRuntime;
    private readonly Func<string, string, List<DutyFlowSourceBuildSpec>> _buildExtraSourceSpecs;
    private readonly Func<string?, string?, IReadOnlyList<DutyFlowSourceBuildSpec>?, List<DutyFlowSourceGroup>> _buildSourceGroups;
    private readonly Func<string, string?> _resolveDutyRootFromFlowFile;

    private readonly DutyFlowCatalog _previewCatalog = new();
    private readonly AsyncPreviewFlowLoader _previewLoader = new();

    private IReadOnlyList<DutyFlowSourceGroup> _sourceGroups = [];
    private PinnedSourceBinding _pinnedBinding;
    private bool _catalogFullLoaded;
    private bool _pendingAutoLevelFullLoad;
    private bool _pendingRepoReloadAfterDuty;
    private uint _visualPreviewScannedTerritoryId;
    private uint _lastMissedRuntimeTerritoryId;
    private bool _previewCatalogFullLoaded;
    private string? _previewLoadedCustomFlowsDir;
    private string? _previewLoadedCustomDutiesDir;
    private string? _previewLoadedBundledDir;
    private string? _previewLoadedUserDir;
    private long _previewLoadedRepoRevision = -1;
    private long _previewLoadedPackGeneration = -1;

    private string? _cachedCustomFlowsRaw;
    private string? _cachedCustomDutiesRaw;
    private string? _cachedBundledFlowsDir;
    private string? _cachedUserFlowsDir;
    private bool _hasCachedFlowsDirs;

    /// <summary>构造副本流程目录协调器。</summary>
    public DutyFlowCatalogCoordinator(
        Configuration configuration,
        RuntimePathLayout? pathLayout,
        DutyFlowCatalog catalog,
        DutyFlowScriptHost? scriptHost,
        DutyFlowRepositoryService? repositoryService,
        IContentPackRuntime? contentPackRuntime,
        Func<string, string, List<DutyFlowSourceBuildSpec>> buildExtraSourceSpecs,
        Func<string?, string?, IReadOnlyList<DutyFlowSourceBuildSpec>?, List<DutyFlowSourceGroup>> buildSourceGroups,
        Func<string, string?> resolveDutyRootFromFlowFile)
    {
        _configuration = configuration;
        _pathLayout = pathLayout;
        _catalog = catalog;
        _scriptHost = scriptHost;
        _repositoryService = repositoryService;
        _contentPackRuntime = contentPackRuntime;
        _buildExtraSourceSpecs = buildExtraSourceSpecs;
        _buildSourceGroups = buildSourceGroups;
        _resolveDutyRootFromFlowFile = resolveDutyRootFromFlowFile;
    }

    /// <summary>UI 预览目录（独立于运行期目录）。</summary>
    public DutyFlowCatalog PreviewCatalog => _previewCatalog;

    /// <summary>后台预览加载任务是否仍在进行中。</summary>
    public bool IsPreviewFlowsLoading => _previewLoader.IsLoading;

    /// <summary>多来源分组目录快照。</summary>
    public IReadOnlyList<DutyFlowSourceGroup> SourceGroups => _sourceGroups;

    /// <summary>多来源分组目录版本号（每次分组快照更新时单调递增）。</summary>
    public int SourceCatalogVersion { get; private set; }

    /// <summary>当前持有的固定来源绑定。</summary>
    public PinnedSourceBinding CurrentPinnedBinding => _pinnedBinding;

    /// <summary>标记待处理的出本后仓库重载。</summary>
    public bool PendingRepoReloadAfterDuty => _pendingRepoReloadAfterDuty;

    /// <summary>预览目录是否已完成全量加载。</summary>
    public bool PreviewCatalogFullLoaded => _previewCatalogFullLoaded;

    /// <summary>运行期目录是否已完成全量加载。</summary>
    public bool CatalogFullLoaded => _catalogFullLoaded;

    /// <summary>是否处于自动练级等待后台全量加载状态。</summary>
    public bool PendingAutoLevelFullLoad => _pendingAutoLevelFullLoad;

    /// <summary>重置运行期缺失标记与延迟重载标记（用于启动/热重载前）。</summary>
    public void ResetReloadFlags()
    {
        _lastMissedRuntimeTerritoryId = 0u;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
    }

    /// <summary>停止或结束周期时清空固定绑定、目录与重载标记。</summary>
    public void ResetOnStop(bool clearScriptHost)
    {
        _pinnedBinding = new PinnedSourceBinding(0u, string.Empty, null);
        _scriptHost?.SetActiveScriptRootOverride(null);
        if (clearScriptHost)
            _scriptHost?.UnloadAll();
        _lastMissedRuntimeTerritoryId = 0u;
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
        _catalog.Clear();
    }

    /// <summary>在框架线程收割已完成的后台预览加载快照（稳态无结果时零锁零分配）。</summary>
    public bool PumpPendingPreviewFlows()
    {
        if (!_previewLoader.TryTakeCompleted(out var completed))
            return false;

        if (!string.IsNullOrEmpty(completed.WarningMessage))
            CoreLogger.Warning(completed.WarningMessage);

        _previewCatalog.AdoptFrom(completed.Catalog);
        UpdateSourceGroups(completed.SourceGroups);
        UpdatePreviewCatalogCacheKeys(
            completed.CustomFlowsDir,
            completed.CustomDutiesDir,
            completed.BundledFlowsDir,
            completed.UserFlowsDir,
            completed.RepoRevision,
            completed.PackGeneration,
            fullLoaded: true);
        if (completed.ResetVisualPreview)
            _visualPreviewScannedTerritoryId = 0u;
        return true;
    }

    /// <summary>内容包运行时快照变更时刷新缓存与脚本 ALC（副本中延后清理运行期目录）。</summary>
    public void OnContentPackSnapshotChanged(bool inActiveDuty)
    {
        // B6 撤权/换角安全门禁：快照变更时立即卸载已加载的旧代流程脚本 ALC。
        _scriptHost?.UnloadAll();
        _previewLoader.InvalidateInFlight();
        _previewCatalogFullLoaded = false;
        _visualPreviewScannedTerritoryId = 0u;
        _lastMissedRuntimeTerritoryId = 0u;

        if (!inActiveDuty)
        {
            _catalog.Clear();
            _catalogFullLoaded = false;
        }
        else
        {
            _pendingRepoReloadAfterDuty = true;
        }
    }

    /// <summary>第三方配置仓库变更后刷新预览目录；副本外立即清理运行目录与脚本缓存，副本内延迟至出本后生效。</summary>
    public void NotifyRepositoriesChanged(bool inActiveDuty)
    {
        ContentPackLocator.InvalidateCache();
        _previewLoader.InvalidateInFlight();
        _previewCatalogFullLoaded = false;
        _visualPreviewScannedTerritoryId = 0u;
        _lastMissedRuntimeTerritoryId = 0u;

        if (!inActiveDuty)
        {
            _pendingRepoReloadAfterDuty = false;
            _scriptHost?.ClearNegativeCache();
            _scriptHost?.UnloadAll();
            _catalog.Clear();
            _catalogFullLoaded = false;
        }
        else
        {
            _pendingRepoReloadAfterDuty = true;
        }

        RequestAvailableFlowsRefresh(forceReload: true);
    }

    /// <summary>退出副本后执行先前延迟的仓库重载清理。</summary>
    public void ApplyPendingRepoReloadIfExitedDuty(bool inDuty)
    {
        if (!_pendingRepoReloadAfterDuty || inDuty)
            return;

        _pendingRepoReloadAfterDuty = false;
        _scriptHost?.ClearNegativeCache();
        _scriptHost?.UnloadAll();
        _catalog.Clear();
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;
        _lastMissedRuntimeTerritoryId = 0u;
    }

    /// <summary>非阻塞地请求刷新 UI 预览流程目录。</summary>
    public void RequestAvailableFlowsRefresh(bool forceReload = false)
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;
        if (!forceReload && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
            return;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        var overlayEntries = BuildOverlayFlowLayerEntries(_repositoryService, _contentPackRuntime);
        var extraSourceSpecs = _buildExtraSourceSpecs(customFlowsDir, customDutiesDir);
        _previewLoader.StartIfNeeded(
            customFlowsDir,
            customDutiesDir,
            officialPackDir,
            bundledFlowsDir,
            userFlowsDir,
            repoRevision,
            packGeneration,
            overlayEntries,
            extraSourceSpecs,
            _buildSourceGroups,
            forceReload);
    }

    /// <summary>等待当前后台预览加载任务完成并立即收割结果（仅供测试使用）。</summary>
    public bool WaitForPendingPreviewFlows(int timeoutMs = 5000)
    {
        var done = _previewLoader.WaitForCompletion(timeoutMs);
        PumpPendingPreviewFlows();
        return done;
    }

    /// <summary>按需扫描可用流程文件供 UI 下拉列表使用（不影响正在运行的 <see cref="_catalog"/>）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetAvailableFlows(bool forceReload = false)
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;
        if (!forceReload && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
            return _previewCatalog.Documents;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        _previewLoader.InvalidateInFlight();
        SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var extraSourceSpecs = _buildExtraSourceSpecs(customFlowsDir, customDutiesDir);
        UpdateSourceGroups(_buildSourceGroups(officialPackDir, bundledFlowsDir, extraSourceSpecs));
        UpdatePreviewCatalogCacheKeys(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration, fullLoaded: true);
        if (forceReload)
            _visualPreviewScannedTerritoryId = 0u;
        return _previewCatalog.Documents;
    }

    /// <summary>为 3D 可视化节点查询按需单文件加载对应地图流程。</summary>
    public bool TryLoadVisualPreviewForTerritory(uint territoryId, out DutyFlowDocument? loadedDoc)
    {
        loadedDoc = null;
        if (territoryId == 0u || _visualPreviewScannedTerritoryId == territoryId)
            return false;

        _visualPreviewScannedTerritoryId = territoryId;
        return TryLoadSingleFlowByTerritory(_previewCatalog, territoryId, keepLastValidOnError: true, out loadedDoc, out _)
            && loadedDoc is not null;
    }

    /// <summary>清除可视化预览已扫描地图缓存。</summary>
    public void ResetVisualPreviewScan() => _visualPreviewScannedTerritoryId = 0u;

    /// <summary>使当前在途的后台预览加载失效。</summary>
    public void InvalidatePreviewLoader() => _previewLoader.InvalidateInFlight();

    /// <summary>更新多来源分组快照并递增版本号。</summary>
    public void UpdateSourceGroups(IReadOnlyList<DutyFlowSourceGroup> groups)
    {
        _sourceGroups = groups;
        SourceCatalogVersion++;
    }

    /// <summary>解析当前 Duties 只读基线与可写用户根目录。</summary>
    public (string? BundledDir, string? UserDir) ResolveDutiesDirectories() =>
        EncounterHost.ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);

    /// <summary>解析当前流程目录（带配置字符串缓存，避免热路径重复拼接路径）。</summary>
    public (string? BundledFlowsDir, string? UserFlowsDir) ResolveFlowsDirectories()
    {
        var custom = _configuration.DutyFlow.CustomFlowsDirectory;
        var customDuties = _configuration.Mechanics.CustomDutiesDirectory;
        if (_hasCachedFlowsDirs
            && string.Equals(_cachedCustomFlowsRaw, custom, StringComparison.Ordinal)
            && string.Equals(_cachedCustomDutiesRaw, customDuties, StringComparison.Ordinal))
        {
            return (_cachedBundledFlowsDir, _cachedUserFlowsDir);
        }

        string? bundledFlows;
        string? userFlows;
        if (!string.IsNullOrWhiteSpace(custom))
        {
            bundledFlows = null;
            userFlows = custom.Trim();
        }
        else
        {
            // Pack v2 布局下，流程文件直接位于 <dutiesRoot>/<dutyKey>/flow.json（不再附加旧 flows/ 子目录）。
            (bundledFlows, userFlows) = ResolveDutiesDirectories();
        }

        _cachedCustomFlowsRaw = custom;
        _cachedCustomDutiesRaw = customDuties;
        _cachedBundledFlowsDir = bundledFlows;
        _cachedUserFlowsDir = userFlows;
        _hasCachedFlowsDirs = true;
        return (bundledFlows, userFlows);
    }

    /// <summary>解析默认录制输出目录。</summary>
    public string? ResolveRecordingFlowsDirectory()
    {
        var customFlows = _configuration.DutyFlow.CustomFlowsDirectory;
        if (!string.IsNullOrWhiteSpace(customFlows))
            return customFlows.Trim();

        var customDuties = _configuration.Mechanics.CustomDutiesDirectory;
        if (!string.IsNullOrWhiteSpace(customDuties))
            return Path.Combine(customDuties.Trim(), "flows");

        return _pathLayout is not null
            ? Path.Combine(_pathLayout.StudioWorkspaceDirectory, "recordings", "duties", "flows")
            : null;
    }

    /// <summary>判断用户是否显式配置了自定义流程或副本目录覆写。</summary>
    public bool HasCustomFlowsOrDutiesOverride() =>
        !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory)
        || !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);

    /// <summary>解析官方内容包根目录。</summary>
    public string? ResolveOfficialPackDirectory(string? bundledDutiesDir)
    {
        if (_pathLayout is not null)
            return _pathLayout.OfficialPackDirectory;

        if (string.IsNullOrWhiteSpace(bundledDutiesDir))
            return null;

        var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledDutiesDir.Trim()));
        return Path.GetDirectoryName(trimmed) ?? trimmed;
    }

    /// <summary>按地图 ID 解析官方内容包中的规范 dutyKey。</summary>
    public string? TryResolveOfficialDutyKeyByTerritory(uint territoryId)
    {
        if (territoryId == 0u)
            return null;

        var (bundledFlowsDir, _) = ResolveFlowsDirectories();
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        if (ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver)
            && resolver.TryResolveFlowByTerritory(territoryId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && IsValidDutyKeySegment(res.DutyKey))
        {
            return res.DutyKey;
        }

        return null;
    }

    /// <summary>在启动周期前按当前场景与方案精准准备运行期流程目录。</summary>
    public void PrepareCatalogForCycleStart(
        DutyRunPlan runPlan,
        bool liveInDuty,
        uint liveTerritoryId,
        byte livePlayerLevel,
        DutyCycleOrchestrator cycle,
        bool running)
    {
        _catalog.Clear();
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;

        if (liveInDuty && liveTerritoryId != 0u)
        {
            var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, liveTerritoryId, cycle, running, preferActiveCycle: false);
            var targetDutyKey = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetDutyKey
                : null;
            var targetConditionId = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetConditionId
                : 0u;
            if (TryResolvePreferredSingleFlowSource(pinnedSourceId, liveTerritoryId, targetDutyKey, targetConditionId, out var liveSource, out var liveScriptRoot))
            {
                if (!_catalog.TryUpsertFile(liveSource.FilePath, liveSource.Priority, out _, out var err, keepLastValidOnError: false, replaceDifferentPath: true)
                    && err is not null)
                {
                    CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
                }
                ApplyScriptRootOverride(liveScriptRoot);
                _pinnedBinding = new PinnedSourceBinding(
                    liveTerritoryId,
                    !string.IsNullOrWhiteSpace(pinnedSourceId) ? pinnedSourceId : string.Empty,
                    liveScriptRoot);
            }
            else
            {
                ApplyScriptRootOverride(null);
            }
            return;
        }

        if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty)
        {
            if (!string.IsNullOrWhiteSpace(runPlan.TargetSourceId)
                && TryResolveFlowFileForPinnedSource(
                    runPlan.TargetSourceId,
                    runPlan.TargetTerritoryId,
                    runPlan.TargetDutyKey,
                    runPlan.TargetConditionId,
                    out var pinnedPath,
                    out var pinnedScriptRoot))
            {
                if (!_catalog.TryUpsertFile(pinnedPath, DutyFlowCatalog.UserPriority, out _, out var pinnedErr, keepLastValidOnError: false, replaceDifferentPath: true)
                    && pinnedErr is not null)
                {
                    CoreLogger.Warning($"DutyFlow data rejected: {pinnedErr.FilePath}: {pinnedErr.Message}");
                }
                ApplyScriptRootOverride(pinnedScriptRoot);
                return;
            }

            ApplyScriptRootOverride(null);
            if (!TryLoadSingleFlowForTarget(
                    _catalog,
                    runPlan.TargetTerritoryId,
                    runPlan.TargetDutyKey,
                    runPlan.TargetConditionId,
                    keepLastValidOnError: false,
                    out _,
                    out var err)
                && err is not null)
            {
                CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
            }
            return;
        }

        if (runPlan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates
            && runPlan.AutoLevelCandidates.Count > 0)
        {
            EnsureFullCatalogForAutoLevel();
            return;
        }

        if (runPlan.LevelBandRules.Count > 0 && livePlayerLevel > 0)
        {
            for (var i = 0; i < runPlan.LevelBandRules.Count; i++)
            {
                var rule = runPlan.LevelBandRules[i];
                if (!rule.MatchesLevel(livePlayerLevel))
                    continue;
                if (rule.TerritoryId == 0u && string.IsNullOrWhiteSpace(rule.DutyKey))
                    continue;

                if (TryLoadSingleFlowForTarget(
                        _catalog,
                        rule.TerritoryId,
                        rule.DutyKey,
                        rule.ContentFinderConditionId,
                        keepLastValidOnError: false,
                        out var matchedDoc,
                        out _)
                    && matchedDoc is not null
                    && livePlayerLevel >= matchedDoc.MinLevel)
                {
                    return;
                }
            }
        }

        EnsureFullCatalogForAutoLevel();
    }

    /// <summary>运行期按需单区补载：进本或切入新副本时仅加载该 TerritoryId 的单份流程。</summary>
    public void EnsureRuntimeDutyLoaded(uint territoryId, DutyRunPlan activePlan, DutyCycleOrchestrator cycle, bool running)
    {
        if (territoryId == 0u)
            return;

        if (_lastMissedRuntimeTerritoryId != 0u && _lastMissedRuntimeTerritoryId != territoryId)
            _lastMissedRuntimeTerritoryId = 0u;

        if (!_catalog.TryGetByTerritory(territoryId, out _) && _lastMissedRuntimeTerritoryId != territoryId)
        {
            var pinnedSourceId = ResolvePinnedSourceIdForTerritory(activePlan, territoryId, cycle, running);
            var pinnedDutyKey = activePlan.SelectionMode == DutySelectionMode.SpecificDuty && activePlan.TargetTerritoryId == territoryId
                ? activePlan.TargetDutyKey
                : null;
            var pinnedConditionId = activePlan.SelectionMode == DutySelectionMode.SpecificDuty && activePlan.TargetTerritoryId == territoryId
                ? activePlan.TargetConditionId
                : 0u;
            DutyFlowLoadError? loadErr = null;
            var loaded = false;
            if (TryResolvePreferredSingleFlowSource(pinnedSourceId, territoryId, pinnedDutyKey, pinnedConditionId, out var runtimeSource, out var runtimeScriptRoot))
            {
                loaded = _catalog.TryUpsertFile(
                    runtimeSource.FilePath,
                    runtimeSource.Priority,
                    out _,
                    out loadErr,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
                if (loaded)
                {
                    ApplyScriptRootOverride(runtimeScriptRoot);
                    if (!string.IsNullOrWhiteSpace(pinnedSourceId))
                        _pinnedBinding = new PinnedSourceBinding(territoryId, pinnedSourceId, runtimeScriptRoot);
                }
            }

            if (!loaded)
            {
                _lastMissedRuntimeTerritoryId = territoryId;
                if (loadErr is not null)
                    CoreLogger.Warning($"DutyFlow data rejected: {loadErr.FilePath}: {loadErr.Message}");
            }
        }

        _pendingAutoLevelFullLoad = false;
    }

    /// <summary>在副本外选本阶段确保自动练级或指定副本目录就绪；返回 <c>true</c> 表示仍在等待后台全量加载。</summary>
    public bool EnsureSelectingDutyCatalogReady(
        DutyCyclePlan plan,
        byte playerLevel,
        out Func<DutyFlowCandidateSpec, DutyFlowDocument?>? pinnedSelection)
    {
        pinnedSelection = null;
        if ((plan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates)
            && ((plan.AutoLevelCandidates.Count > 0 && !_previewCatalogFullLoaded)
                || (plan.AutoLevelCandidates.Count == 0
                    && !_catalogFullLoaded
                    && !TryEnsureMatchingLevelBandRuleLoaded(plan, playerLevel))))
        {
            if (!_pendingAutoLevelFullLoad)
                EnsureFullCatalogForAutoLevel();

            if (_pendingAutoLevelFullLoad)
            {
                if (_previewCatalogFullLoaded && !_previewLoader.IsLoading)
                {
                    _catalog.AdoptFrom(_previewCatalog);
                    _catalogFullLoaded = true;
                    _pendingAutoLevelFullLoad = false;
                }
                else
                {
                    return true;
                }
            }
        }
        else if (plan.SelectionMode == DutySelectionMode.SpecificDuty)
        {
            EnsureSpecificDutyLoadedInCatalog(plan, out pinnedSelection);
        }

        return false;
    }

    /// <summary>在副本内按当前地图 ID 执行单文件原子热重载。</summary>
    public bool ReloadInDuty(
        DutyRunPlan runPlan,
        uint liveTerritoryId,
        DutyCycleOrchestrator cycle,
        bool running,
        out DutyFlowReloadResult reloadResult,
        out DutyFlowLoadError? activeFileError)
    {
        activeFileError = null;
        if (liveTerritoryId == 0u)
        {
            reloadResult = new DutyFlowReloadResult(false, _catalog.Documents.Count, 0, []);
            return false;
        }

        var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, liveTerritoryId, cycle, running, preferActiveCycle: running);
        var pinnedDutyKey = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
            ? runPlan.TargetDutyKey
            : (cycle.SelectedDocument?.TerritoryId == liveTerritoryId ? cycle.SelectedDocument.DutyKey : null);
        var pinnedConditionId = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
            ? runPlan.TargetConditionId
            : (cycle.SelectedDocument?.TerritoryId == liveTerritoryId ? cycle.SelectedDocument.ContentFinderConditionId : 0u);
        if (TryResolvePreferredSingleFlowSource(pinnedSourceId, liveTerritoryId, pinnedDutyKey, pinnedConditionId, out var singleSource, out var singleScriptRoot))
        {
            var prevVer = _catalog.Version;
            var upserted = _catalog.TryUpsertFile(
                singleSource.FilePath,
                singleSource.Priority,
                out _,
                out activeFileError,
                keepLastValidOnError: true,
                replaceDifferentPath: true);
            ApplyScriptRootOverride(singleScriptRoot);
            if (!string.IsNullOrWhiteSpace(pinnedSourceId))
                SetPinnedBinding(liveTerritoryId, pinnedSourceId, singleScriptRoot);
            reloadResult = new DutyFlowReloadResult(
                _catalog.Version != prevVer,
                _catalog.Documents.Count,
                activeFileError is null ? 0 : 1,
                activeFileError is null ? [] : [activeFileError]);

            if (activeFileError is not null)
            {
                CoreLogger.Warning($"DutyFlow reload issue: {activeFileError.FilePath}: {activeFileError.Message}");
            }
            else if (upserted)
            {
                _previewLoader.InvalidateInFlight();
                _previewCatalog.TryUpsertFile(
                    singleSource.FilePath,
                    singleSource.Priority,
                    out _,
                    out _,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
            }
            return upserted;
        }

        var removed = _catalog.RemoveByTerritory(liveTerritoryId);
        _previewCatalog.RemoveByTerritory(liveTerritoryId);
        reloadResult = new DutyFlowReloadResult(removed, _catalog.Documents.Count, 0, []);
        return false;
    }

    /// <summary>判断是否至少存在一种可用的流程数据来源（官方包、自定义目录、第三方仓库或已授权内容包）。</summary>
    public bool HasAnyFlowSource(bool hasCustomOverride, string? officialPackDir, string? bundledFlowsDir, string? userFlowsDir)
    {
        var hasPack = !hasCustomOverride
            && !string.IsNullOrWhiteSpace(officialPackDir)
            && File.Exists(Path.Combine(officialPackDir, "pack.json"));
        var hasBundled = !string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir);
        var hasUser = !string.IsNullOrWhiteSpace(userFlowsDir) && Directory.Exists(userFlowsDir);
        var hasRepo = !hasCustomOverride && _repositoryService is not null && _repositoryService.GetEnabledInstalledPackages().Count > 0;
        var hasAuthorizedPackFlow = !hasCustomOverride && _contentPackRuntime is not null && _contentPackRuntime.Current.FlowEntries.Count > 0;
        return hasPack || hasBundled || hasUser || hasRepo || hasAuthorizedPackFlow;
    }

    /// <summary>在副本外执行热重载（支持自定义目录全量同步或 Pack v2 单目标重载）。</summary>
    public bool ReloadOutOfDuty(
        DutyRunPlan runPlan,
        bool hasCustomOverride,
        string? bundledFlowsDir,
        string? userFlowsDir,
        DutyCycleOrchestrator cycle,
        bool running,
        out DutyFlowReloadResult reloadResult,
        out string feedback)
    {
        if (hasCustomOverride)
        {
            SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out reloadResult);
            _catalogFullLoaded = true;
            foreach (var err in reloadResult.Errors)
                CoreLogger.Warning($"DutyFlow reload issue: {err.FilePath}: {err.Message}");

            _previewLoader.InvalidateInFlight();
            SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out _);
            var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
            var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
            UpdatePreviewCatalogCacheKeys(
                customFlowsDir,
                customDutiesDir,
                bundledFlowsDir,
                userFlowsDir,
                _repositoryService?.ContentRevision ?? 0L,
                _contentPackRuntime?.Current.Generation ?? 0L,
                fullLoaded: true);

            feedback = reloadResult.ErrorCount == 0
                ? $"Reloaded {reloadResult.LoadedCount} flows (not in duty)."
                : $"Reload completed with {reloadResult.ErrorCount} error(s).";
            return reloadResult.ErrorCount == 0;
        }

        // Pack v2 副本外热重载：指定副本仅重载目标单文件，自动练级后台异步刷新，避免主线程同步读 76 份 JSON。
        if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty
            && (runPlan.TargetTerritoryId != 0u || !string.IsNullOrWhiteSpace(runPlan.TargetDutyKey) || runPlan.TargetConditionId != 0u))
        {
            DutyFlowLoadError? targetErr = null;
            var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, runPlan.TargetTerritoryId, cycle, running, preferActiveCycle: false);
            if (TryResolvePreferredSingleFlowSource(pinnedSourceId, runPlan.TargetTerritoryId, runPlan.TargetDutyKey, runPlan.TargetConditionId, out var targetSource, out var targetScriptRoot))
            {
                var prevVer = _catalog.Version;
                var ok = _catalog.TryUpsertFile(
                    targetSource.FilePath,
                    targetSource.Priority,
                    out _,
                    out targetErr,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
                ApplyScriptRootOverride(targetScriptRoot);
                _catalogFullLoaded = false;
                reloadResult = new DutyFlowReloadResult(
                    _catalog.Version != prevVer,
                    _catalog.Documents.Count,
                    targetErr is null ? 0 : 1,
                    targetErr is null ? [] : [targetErr]);
                if (targetErr is not null)
                    CoreLogger.Warning($"DutyFlow reload issue: {targetErr.FilePath}: {targetErr.Message}");
                if (ok)
                    _previewCatalog.TryUpsertFile(targetSource.FilePath, targetSource.Priority, out _, out _, keepLastValidOnError: true, replaceDifferentPath: true);
            }
            else
            {
                var removed = runPlan.TargetTerritoryId != 0u && _catalog.RemoveByTerritory(runPlan.TargetTerritoryId);
                if (runPlan.TargetTerritoryId != 0u)
                    _previewCatalog.RemoveByTerritory(runPlan.TargetTerritoryId);
                _catalogFullLoaded = false;
                reloadResult = new DutyFlowReloadResult(removed, _catalog.Documents.Count, 0, []);
            }

            _previewCatalogFullLoaded = false;
            RequestAvailableFlowsRefresh(forceReload: false);
            feedback = targetErr is null
                ? $"Reloaded {_catalog.Documents.Count} flow(s) (not in duty)."
                : $"Reload completed with 1 error(s): {targetErr.Message}";
            return targetErr is null;
        }

        _catalog.Clear();
        _catalogFullLoaded = false;
        _previewCatalogFullLoaded = false;
        _visualPreviewScannedTerritoryId = 0u;
        RequestAvailableFlowsRefresh(forceReload: false);
        reloadResult = new DutyFlowReloadResult(true, 0, 0, []);
        feedback = "Reloaded flows (not in duty).";
        return true;
    }

    /// <summary>尝试按等级段规则加载单份匹配流程。</summary>
    public bool TryEnsureMatchingLevelBandRuleLoaded(DutyCyclePlan plan, byte playerLevel)
    {
        if (playerLevel == 0 || plan.LevelBandRules.Count == 0)
            return false;

        for (var i = 0; i < plan.LevelBandRules.Count; i++)
        {
            var rule = plan.LevelBandRules[i];
            if (!rule.MatchesLevel(playerLevel))
                continue;
            if (rule.TerritoryId == 0u && string.IsNullOrWhiteSpace(rule.DutyKey))
                continue;

            DutyFlowDocument? matched = null;
            if (rule.TerritoryId != 0u && _catalog.TryGetByTerritory(rule.TerritoryId, out var byTerr))
                matched = byTerr;
            else if (!string.IsNullOrWhiteSpace(rule.DutyKey) && _catalog.TryGetByDutyKey(rule.DutyKey, out var byKey))
                matched = byKey;
            else if (TryLoadSingleFlowForTarget(
                _catalog,
                rule.TerritoryId,
                rule.DutyKey,
                rule.ContentFinderConditionId,
                keepLastValidOnError: true,
                out var loaded,
                out _))
            {
                matched = loaded;
            }

            if (matched is not null && playerLevel >= matched.MinLevel)
                return true;
        }

        return false;
    }

    /// <summary>确保自动练级所需全量流程目录已同步或投递后台加载。</summary>
    public void EnsureFullCatalogForAutoLevel()
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;

        if (_previewCatalogFullLoaded && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
        {
            _catalog.AdoptFrom(_previewCatalog);
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        if (!string.IsNullOrWhiteSpace(customFlowsDir) || !string.IsNullOrWhiteSpace(customDutiesDir))
        {
            var targetDir = !string.IsNullOrWhiteSpace(customFlowsDir) ? customFlowsDir : customDutiesDir;
            if (!Directory.Exists(targetDir))
            {
                _catalog.Clear();
                _catalogFullLoaded = true;
                _pendingAutoLevelFullLoad = false;
                CoreLogger.Warning($"DutyFlow data directory not found: {targetDir}");
                return;
            }

            SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
            foreach (var error in _catalog.LastErrors)
                CoreLogger.Warning($"DutyFlow data rejected: {error.FilePath}: {error.Message}");
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        // Pack v2 官方冷启动自动练级：交由后台加载器物化全部 flow 桶，绝不在 60fps 框架线程同步读 76 份 JSON。
        RequestAvailableFlowsRefresh(forceReload: false);
        if (_previewCatalogFullLoaded && !_previewLoader.IsLoading)
        {
            _catalog.AdoptFrom(_previewCatalog);
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        _pendingAutoLevelFullLoad = true;
    }

    /// <summary>确保指定副本已在运行期目录中加载；若尚未打开预览页且指定了来源，则输出仅匹配该来源的临时解析器。</summary>
    public void EnsureSpecificDutyLoadedInCatalog(
        DutyCyclePlan plan,
        out Func<DutyFlowCandidateSpec, DutyFlowDocument?>? pinnedSelection)
    {
        pinnedSelection = null;
        if (!string.IsNullOrWhiteSpace(plan.TargetSourceId))
        {
            if (TryResolveFlowFileForPinnedSource(
                    plan.TargetSourceId,
                    plan.TargetTerritoryId,
                    plan.TargetDutyKey,
                    plan.TargetConditionId,
                    out var pinnedPath,
                    out var pinnedScriptRoot))
            {
                _catalog.TryUpsertFile(pinnedPath, DutyFlowCatalog.UserPriority, out var loaded, out _, keepLastValidOnError: true, replaceDifferentPath: true);
                ApplyScriptRootOverride(pinnedScriptRoot);
                // 未打开预览页时，来源分组尚未构建。当前选本只认刚按指定来源读取的文件，
                // 不回退到可能被其他仓库覆盖的合并目录，也不在运行帧加载整个预览。
                if (_sourceGroups.Count == 0)
                {
                    var target = new DutyFlowCandidateSpec(plan.TargetSourceId, plan.TargetTerritoryId,
                        plan.TargetConditionId, plan.TargetDutyKey ?? string.Empty);
                    // 与预览一样优先按区域匹配，允许仓库改名和流程省略排本编号，仍拒绝冲突的数字标识。
                    var matches = loaded != null && RepositorySourceArbiter.MatchesDuty(
                        target.TerritoryId, target.TerritoryId == 0 ? target.DutyKey : null, target.ContentFinderConditionId,
                        loaded.TerritoryId, loaded.DutyKey, loaded.ContentFinderConditionId);
                    pinnedSelection = candidate => candidate == target && matches ? loaded : null;
                }
            }
            return;
        }

        if ((plan.TargetTerritoryId != 0u && _catalog.TryGetByTerritory(plan.TargetTerritoryId, out _))
            || (!string.IsNullOrWhiteSpace(plan.TargetDutyKey) && _catalog.TryGetByDutyKey(plan.TargetDutyKey, out _))
            || (plan.TargetConditionId != 0u && _catalog.TryGetByConditionId(plan.TargetConditionId, out _)))
        {
            return;
        }

        if (plan.TargetTerritoryId != 0u && _lastMissedRuntimeTerritoryId == plan.TargetTerritoryId)
            return;

        if (!TryLoadSingleFlowForTarget(
                _catalog,
                plan.TargetTerritoryId,
                plan.TargetDutyKey,
                plan.TargetConditionId,
                keepLastValidOnError: true,
                out _,
                out var err))
        {
            if (plan.TargetTerritoryId != 0u)
                _lastMissedRuntimeTerritoryId = plan.TargetTerritoryId;
            if (err is not null)
                CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
        }
    }

    /// <summary>按地图 ID 单文件惰性加载流程。</summary>
    public bool TryLoadSingleFlowByTerritory(
        DutyFlowCatalog targetCatalog,
        uint territoryId,
        bool keepLastValidOnError,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error,
        bool replaceDifferentPath = false)
        => TryLoadSingleFlowForTarget(
            targetCatalog,
            territoryId,
            dutyKey: null,
            conditionId: 0u,
            keepLastValidOnError,
            out document,
            out error,
            replaceDifferentPath);

    /// <summary>按副本标识单文件惰性加载流程。</summary>
    public bool TryLoadSingleFlowForTarget(
        DutyFlowCatalog targetCatalog,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        bool keepLastValidOnError,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error,
        bool replaceDifferentPath = false)
    {
        document = null;
        error = null;
        if (territoryId == 0u && string.IsNullOrWhiteSpace(dutyKey) && conditionId == 0u)
            return false;

        if (!TryResolveCurrentSingleFlowSource(territoryId, dutyKey, conditionId, out var source))
            return false;

        return targetCatalog.TryUpsertFile(
            source.FilePath,
            source.Priority,
            out document,
            out error,
            keepLastValidOnError,
            replaceDifferentPath);
    }

    /// <summary>尝试解析固定来源对应的流程文件与脚本根目录。</summary>
    public bool TryResolveFlowFileForPinnedSource(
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
                    scriptRoot = _resolveDutyRootFromFlowFile(filePath);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>解析指定地图当前应使用的固定来源 ID。</summary>
    public string? ResolvePinnedSourceIdForTerritory(
        DutyRunPlan runPlan,
        uint territoryId,
        DutyCycleOrchestrator cycle,
        bool running,
        bool preferActiveCycle = true)
    {
        if (preferActiveCycle && running)
        {
            if (!string.IsNullOrWhiteSpace(cycle.SelectedSourceId)
                && (territoryId == 0u || cycle.SelectedDocument is null || cycle.SelectedDocument.TerritoryId == territoryId))
            {
                return cycle.SelectedSourceId.Trim();
            }

            if (!string.IsNullOrWhiteSpace(_pinnedBinding.SourceId)
                && (territoryId == 0u || _pinnedBinding.TerritoryId == 0u || _pinnedBinding.TerritoryId == territoryId))
            {
                return _pinnedBinding.SourceId.Trim();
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

    /// <summary>优先解析固定来源流程文件，未命中时回退至默认四层优先级。</summary>
    public bool TryResolvePreferredSingleFlowSource(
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

    /// <summary>同步当前周期选中的文档与脚本根目录覆写绑定。</summary>
    public void SyncSelectedSourceExecutionBinding(DutyCycleOrchestrator cycle)
    {
        var selectedDoc = cycle.SelectedDocument;
        var selectedSourceId = cycle.SelectedSourceId;
        var selectedTerr = selectedDoc?.TerritoryId ?? 0u;
        if (selectedTerr == _pinnedBinding.TerritoryId
            && string.Equals(selectedSourceId, _pinnedBinding.SourceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (selectedDoc is null || string.IsNullOrWhiteSpace(selectedSourceId))
        {
            _pinnedBinding = new PinnedSourceBinding(selectedTerr, selectedSourceId ?? string.Empty, null);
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
            _pinnedBinding = new PinnedSourceBinding(selectedTerr, selectedSourceId, pinnedScriptRoot);
            ApplyScriptRootOverride(pinnedScriptRoot);
        }
        else
        {
            _pinnedBinding = new PinnedSourceBinding(selectedTerr, selectedSourceId, null);
            ApplyScriptRootOverride(null);
        }
    }

    /// <summary>更新固定来源绑定并同步脚本根目录覆写。</summary>
    public void SetPinnedBinding(uint territoryId, string? sourceId, string? scriptRoot)
    {
        _pinnedBinding = new PinnedSourceBinding(territoryId, sourceId ?? string.Empty, scriptRoot);
        ApplyScriptRootOverride(scriptRoot);
    }

    /// <summary>设置脚本宿主活跃根目录覆写（值未变化时跳过）。</summary>
    public void ApplyScriptRootOverride(string? scriptRoot)
    {
        if (string.Equals(_pinnedBinding.ScriptRoot, scriptRoot, StringComparison.OrdinalIgnoreCase))
            return;

        _pinnedBinding = _pinnedBinding with { ScriptRoot = scriptRoot };
        _scriptHost?.SetActiveScriptRootOverride(scriptRoot);
    }

    /// <summary>更新预览目录缓存键。</summary>
    public void UpdatePreviewCatalogCacheKeys(
        string customFlowsDir,
        string customDutiesDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        long repoRevision,
        long packGeneration,
        bool fullLoaded)
    {
        _previewCatalogFullLoaded = fullLoaded;
        _previewLoadedCustomFlowsDir = customFlowsDir;
        _previewLoadedCustomDutiesDir = customDutiesDir;
        _previewLoadedBundledDir = bundledFlowsDir;
        _previewLoadedUserDir = userFlowsDir;
        _previewLoadedRepoRevision = repoRevision;
        _previewLoadedPackGeneration = packGeneration;
    }

    /// <summary>全量同步流程目录。</summary>
    public int SyncFlowsCatalog(
        DutyFlowCatalog catalog,
        string? bundledFlowsDir,
        string? userFlowsDir,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult)
    {
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var overlayEntries = BuildOverlayFlowLayerEntries(_repositoryService, _contentPackRuntime);
        var count = LoadFlowsCatalogStatic(
            catalog,
            customFlowsDir,
            customDutiesDir,
            officialPackDir,
            bundledFlowsDir,
            userFlowsDir,
            overlayEntries,
            keepLastValidOnError,
            out reloadResult,
            out var warning);
        if (!string.IsNullOrEmpty(warning))
            CoreLogger.Warning(warning);
        return count;
    }

    /// <summary>判断给定文件路径是否处于缓存目录（.cache）下。</summary>
    public static bool IsInCacheDirectory(string rootDir, string filePath)
    {
        var relative = Path.GetRelativePath(rootDir, filePath);
        var dir = Path.GetDirectoryName(relative);
        if (string.IsNullOrEmpty(dir))
            return false;

        var segments = dir.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var i = 0; i < segments.Length; i++)
        {
            if (string.Equals(segments[i], ".cache", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>校验副本键是否为安全的路径段。</summary>
    public static bool IsValidDutyKeySegment(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;

        var trimmed = dutyKey.AsSpan().Trim();
        if (trimmed.IsEmpty)
            return false;

        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            var ok = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c == '_'
                || c == '-';
            if (!ok)
                return false;
        }

        return true;
    }

    /// <summary>解析安全的副本键路径段（非法时回退 <c>duty_&lt;territoryId&gt;</c>）。</summary>
    public static string ResolveSafeDutyKeySegment(string? dutyKey, uint territoryId) =>
        IsValidDutyKeySegment(dutyKey) ? dutyKey!.Trim() : $"duty_{territoryId}";

    /// <summary>释放后台预览加载器。</summary>
    public void Dispose() => _previewLoader.Dispose();

    private bool TryResolveCurrentSingleFlowSource(
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out ResolvedFlowSource source)
    {
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        return TryResolveSingleFlowSource(
            territoryId,
            dutyKey,
            conditionId,
            customFlowsDir,
            customDutiesDir,
            officialPackDir,
            bundledFlowsDir,
            userFlowsDir,
            _repositoryService,
            _contentPackRuntime,
            out source);
    }

    private static bool TryResolveSingleFlowSource(
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        string customFlowsDirectory,
        string customDutiesDirectory,
        string? officialPackDir,
        string? bundledDutiesDir,
        string? userFlowsDir,
        DutyFlowRepositoryService? repositoryService,
        IContentPackRuntime? contentPackRuntime,
        out ResolvedFlowSource source)
    {
        source = default;
        var validDutyKey = IsValidDutyKeySegment(dutyKey) ? dutyKey!.Trim() : null;

        // 1) 自定义覆盖目录（CustomFlowsDirectory / CustomDutiesDirectory）完全替代官方包与第三方仓库，不查包索引。
        if (!string.IsNullOrWhiteSpace(customFlowsDirectory) || !string.IsNullOrWhiteSpace(customDutiesDirectory))
        {
            var customRoot = !string.IsNullOrWhiteSpace(customFlowsDirectory)
                ? customFlowsDirectory.Trim()
                : customDutiesDirectory.Trim();
            if (!Directory.Exists(customRoot))
                return false;

            if (TryProbeDirectFlowFile(customRoot, territoryId, validDutyKey, includeDutiesSubdir: true, out var directCustom))
            {
                source = new ResolvedFlowSource(directCustom, DutyFlowCatalog.UserPriority);
                return true;
            }

            if (TryFindMatchingFlowInDirectory(customRoot, territoryId, validDutyKey, conditionId, out var scannedCustom))
            {
                source = new ResolvedFlowSource(scannedCustom, DutyFlowCatalog.UserPriority);
                return true;
            }

            return false;
        }

        _ = userFlowsDir;
        ContentPackResolution? packRes = null;
        if (ContentPackLocator.TryCreate(officialPackDir, bundledDutiesDir, out var resolver) && !resolver.IsEmpty)
        {
            if (territoryId != 0u
                && resolver.TryResolveFlowByTerritory(territoryId, out var byTerr)
                && byTerr.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byTerr;
            }
            else if (validDutyKey is not null
                && resolver.TryResolve(validDutyKey, ContentPackRoles.Flow, "default", out var byKey)
                && byKey.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byKey;
            }
            else if (conditionId != 0u
                && resolver.TryResolveFlowByConditionId(conditionId, out var byCfc)
                && byCfc.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byCfc;
            }
        }

        var officialKey = packRes is not null && IsValidDutyKeySegment(packRes.DutyKey)
            ? packRes.DutyKey
            : null;

        ResolvedPackEntry? local = null;
        if (contentPackRuntime is not null)
        {
            foreach (var entry in contentPackRuntime.Current.FlowEntries)
            {
                if (!entry.IsOfficial
                    && RepositorySourceArbiter.MatchesDuty(territoryId, validDutyKey, conditionId,
                        entry.TerritoryId, entry.DutyKey, entry.CfcId, officialKey)
                    && File.Exists(entry.AbsolutePath))
                {
                    local = entry;
                    break;
                }
            }
        }

        var selected = RepositorySourceArbiter.Resolve(local, repositoryService, packRes?.AbsolutePath,
            territoryId, validDutyKey, conditionId, officialDuty: officialKey);
        if (string.IsNullOrWhiteSpace(selected.Path))
            return false;

        source = new ResolvedFlowSource(selected.Path, selected.Priority);
        return true;
    }

    private static bool TryProbeDirectFlowFile(
        string rootDir,
        uint territoryId,
        string? validDutyKey,
        bool includeDutiesSubdir,
        out string matchedPath)
    {
        if (validDutyKey is not null)
        {
            var canonical = Path.Combine(rootDir, validDutyKey, DutyFlowCatalog.CanonicalFileName);
            if (File.Exists(canonical))
            {
                matchedPath = canonical;
                return true;
            }

            if (includeDutiesSubdir)
            {
                var nested = Path.Combine(rootDir, "duties", validDutyKey, DutyFlowCatalog.CanonicalFileName);
                if (File.Exists(nested))
                {
                    matchedPath = nested;
                    return true;
                }
            }

            var flatKey = Path.Combine(rootDir, $"{validDutyKey}.flow.json");
            if (File.Exists(flatKey))
            {
                matchedPath = flatKey;
                return true;
            }
        }

        if (territoryId != 0u)
        {
            var flatTid = Path.Combine(rootDir, $"{territoryId}.flow.json");
            if (File.Exists(flatTid))
            {
                matchedPath = flatTid;
                return true;
            }

            var recordedDefault = Path.Combine(rootDir, $"duty_{territoryId}", DutyFlowCatalog.CanonicalFileName);
            if (File.Exists(recordedDefault))
            {
                matchedPath = recordedDefault;
                return true;
            }
        }

        matchedPath = string.Empty;
        return false;
    }

    private static bool TryFindMatchingFlowInDirectory(
        string rootDir,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out string matchedPath)
    {
        matchedPath = string.Empty;
        List<string> files;
        try
        {
            files = [];
            foreach (var file in Directory.EnumerateFiles(rootDir, "*.json", SearchOption.AllDirectories))
            {
                if (DutyFlowCatalog.IsFlowFilePath(file) && !IsInCacheDirectory(rootDir, file))
                    files.Add(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }

        if (files.Count == 0)
            return false;

        files.Sort(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            if (!TryReadFlowIdentity(file, out var fTerr, out var fKey, out var fCfc))
                continue;

            var matched = (territoryId != 0u && fTerr == territoryId)
                || (!string.IsNullOrWhiteSpace(dutyKey) && string.Equals(fKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                || (conditionId != 0u && fCfc == conditionId);
            if (matched)
            {
                matchedPath = file;
                return true;
            }
        }

        return false;
    }

    private static bool TryReadFlowIdentity(
        string filePath,
        out uint territoryId,
        out string? dutyKey,
        out uint conditionId)
    {
        territoryId = 0u;
        dutyKey = null;
        conditionId = 0u;

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }

        try
        {
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName)
                    return false;

                var propName = reader.GetString();
                if (!reader.Read())
                    return false;

                if (string.Equals(propName, "territoryId", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out var tid))
                        territoryId = tid;
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (string.Equals(propName, "dutyKey", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.String)
                        dutyKey = reader.GetString();
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (string.Equals(propName, "contentFinderConditionId", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out var cfc))
                        conditionId = cfc;
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                {
                    reader.Skip();
                }

                if (territoryId != 0u && !string.IsNullOrWhiteSpace(dutyKey) && conditionId != 0u)
                    break;
            }

            return territoryId != 0u || !string.IsNullOrWhiteSpace(dutyKey) || conditionId != 0u;
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    private bool IsPreviewSourcesChanged(
        string customFlowsDir,
        string customDutiesDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        long repoRevision,
        long packGeneration) =>
        !_previewCatalogFullLoaded
        || _previewLoadedRepoRevision != repoRevision
        || _previewLoadedPackGeneration != packGeneration
        || !string.Equals(_previewLoadedCustomFlowsDir, customFlowsDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedCustomDutiesDir, customDutiesDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<(string Path, int Priority)>? BuildOverlayFlowLayerEntries(
        DutyFlowRepositoryService? repositoryService,
        IContentPackRuntime? contentPackRuntime)
    {
        List<(string Path, int Priority)>? entries = null;

        if (repositoryService is not null)
        {
            var packages = repositoryService.GetEnabledInstalledPackages();
            if (packages.Count > 0)
            {
                entries ??= [];
                var count = packages.Count;
                for (var i = 0; i < count; i++)
                {
                    var pkg = packages[i];
                    var priority = DutyFlowCatalog.RepositoryPriority + (count - 1 - i);
                    for (var j = 0; j < pkg.Flows.Count; j++)
                    {
                        if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, pkg.Flows[j].RelativePath, out var fullPath)
                            && File.Exists(fullPath))
                        {
                            entries.Add((fullPath, priority));
                        }
                    }
                }
            }
        }

        if (contentPackRuntime is not null)
        {
            var overlayFlows = contentPackRuntime.Current.FlowEntries;
            for (var i = 0; i < overlayFlows.Count; i++)
            {
                var flow = overlayFlows[i];
                if (flow.IsOfficial || string.IsNullOrWhiteSpace(flow.AbsolutePath) || !File.Exists(flow.AbsolutePath))
                    continue;

                entries ??= [];
                entries.Add((Path.GetFullPath(flow.AbsolutePath), DutyFlowCatalog.UserPriority));
            }
        }

        return entries is { Count: > 0 } ? entries : null;
    }

    private static int LoadFlowsCatalogStatic(
        DutyFlowCatalog catalog,
        string customFlowsDirectory,
        string customDutiesDirectory,
        string? officialPackDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        IReadOnlyList<(string Path, int Priority)>? repoEntries,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult,
        out string? warningMessage)
    {
        warningMessage = null;
        if (!string.IsNullOrWhiteSpace(customFlowsDirectory) || !string.IsNullOrWhiteSpace(customDutiesDirectory))
        {
            var customTarget = !string.IsNullOrWhiteSpace(customFlowsDirectory)
                ? customFlowsDirectory.Trim()
                : customDutiesDirectory.Trim();
            catalog.TrySyncSourcesAtomic(null, repoFileEntries: null, bundledDirectoryPath: null, userDirectoryPath: customTarget, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        _ = userFlowsDir;

        if (!ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver) || resolver.IsEmpty)
        {
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var flowEntries = resolver.GetEntriesByRole(ContentPackRoles.Flow);
        if (flowEntries.Count == 0)
        {
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bundledFiles = new List<string>(flowEntries.Count);
        try
        {
            for (var i = 0; i < flowEntries.Count; i++)
            {
                var entry = flowEntries[i];
                if (!resolver.TryResolve(entry.DutyKey, ContentPackRoles.Flow, entry.Variant, sourceId: entry.SourceId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                    continue;
                var fullPath = Path.GetFullPath(resolution.AbsolutePath);
                if (seenPaths.Add(fullPath))
                    bundledFiles.Add(fullPath);
            }

            catalog.TrySyncSourcesAtomic(bundledFiles, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warningMessage = $"DutyFlow pack path resolution failed: {ex.Message}";
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
    }

    private readonly record struct PendingPreviewLoad(
        long Generation,
        string CustomFlowsDir,
        string CustomDutiesDir,
        string? BundledFlowsDir,
        string? UserFlowsDir,
        long RepoRevision,
        long PackGeneration,
        DutyFlowCatalog Catalog,
        IReadOnlyList<DutyFlowSourceGroup> SourceGroups,
        bool ResetVisualPreview,
        string? WarningMessage);

    /// <summary>后台线程执行官方内容包校验与流程 JSON 解析，完成后交回框架线程原子接管。</summary>
    [SuppressMessage("AEAssist4", "AEAS0011",
        Justification = "Lock guards handoff of the staged DutyFlowCatalog built on the background worker back to the framework thread.")]
    private sealed class AsyncPreviewFlowLoader : IDisposable
    {
        private readonly ManagedBackgroundWorkHost _work = new(nameof(AsyncPreviewFlowLoader));
        private readonly object _lock = new();
        private long _generation;
        private int _inFlight;
        private int _hasPending;
        private bool _disposed;
        private string? _inFlightCustomFlowsDir;
        private string? _inFlightCustomDutiesDir;
        private string? _inFlightOfficialPackDir;
        private string? _inFlightBundledDir;
        private string? _inFlightUserDir;
        private long _inFlightRepoRevision;
        private long _inFlightPackGeneration;
        private PendingPreviewLoad? _pending;
        private Task? _activeTask;

        public bool IsLoading => Volatile.Read(ref _inFlight) != 0;

        public void StartIfNeeded(
            string customFlowsDir,
            string customDutiesDir,
            string? officialPackDir,
            string? bundledFlowsDir,
            string? userFlowsDir,
            long repoRevision,
            long packGeneration,
            IReadOnlyList<(string Path, int Priority)>? repoEntries,
            IReadOnlyList<DutyFlowSourceBuildSpec>? extraSourceSpecs,
            Func<string?, string?, IReadOnlyList<DutyFlowSourceBuildSpec>?, List<DutyFlowSourceGroup>> buildSourceGroups,
            bool forceReload)
        {
            lock (_lock)
            {
                if (_disposed)
                    return;

                if (!forceReload
                    && Volatile.Read(ref _inFlight) != 0
                    && _inFlightRepoRevision == repoRevision
                    && _inFlightPackGeneration == packGeneration
                    && string.Equals(_inFlightCustomFlowsDir, customFlowsDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightCustomDutiesDir, customDutiesDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightOfficialPackDir, officialPackDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var gen = ++_generation;
                _inFlightCustomFlowsDir = customFlowsDir;
                _inFlightCustomDutiesDir = customDutiesDir;
                _inFlightOfficialPackDir = officialPackDir;
                _inFlightBundledDir = bundledFlowsDir;
                _inFlightUserDir = userFlowsDir;
                _inFlightRepoRevision = repoRevision;
                _inFlightPackGeneration = packGeneration;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 1);

                _activeTask = _work.Run(token =>
                {
                    if (token.IsCancellationRequested)
                        return;
                    var staged = new DutyFlowCatalog();
                    IReadOnlyList<DutyFlowSourceGroup> sourceGroups = [];
                    string? warning = null;
                    try
                    {
                        LoadFlowsCatalogStatic(
                            staged,
                            customFlowsDir,
                            customDutiesDir,
                            officialPackDir,
                            bundledFlowsDir,
                            userFlowsDir,
                            repoEntries,
                            keepLastValidOnError: false,
                            out _,
                            out warning);
                        if (token.IsCancellationRequested)
                            return;
                        sourceGroups = buildSourceGroups(officialPackDir, bundledFlowsDir, extraSourceSpecs);
                    }
                    catch (Exception ex)
                    {
                        warning = $"DutyFlow background preview load failed: {ex.Message}";
                    }

                    lock (_lock)
                    {
                        if (_disposed || gen != _generation)
                            return;
                        _pending = new PendingPreviewLoad(gen, customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration, staged, sourceGroups, forceReload, warning);
                        Volatile.Write(ref _hasPending, 1);
                        Volatile.Write(ref _inFlight, 0);
                    }
                });
            }
        }

        public bool TryTakeCompleted(out PendingPreviewLoad result)
        {
            if (Volatile.Read(ref _hasPending) == 0)
            {
                result = default;
                return false;
            }

            lock (_lock)
            {
                var pending = _pending;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                if (pending is { } value && value.Generation == _generation)
                {
                    result = value;
                    return true;
                }

                result = default;
                return false;
            }
        }

        public void InvalidateInFlight()
        {
            lock (_lock)
            {
                _generation++;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 0);
            }
        }

        [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Offline preview harness waits for the pending catalog.")]
        public bool WaitForCompletion(int timeoutMs)
        {
            Task? task;
            lock (_lock)
                task = _activeTask;

            return ManagedBackgroundWorkHost.WaitForOffline(task, TimeSpan.FromMilliseconds(timeoutMs));
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _generation++;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 0);
            }
            _work.Dispose();
        }
    }
}
