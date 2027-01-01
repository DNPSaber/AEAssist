using AEAssist4.Framework.Async;
using AEAssist4.Framework.Diagnostics;

namespace AEAssist4.ContentPacks.UI;

/// <summary>内容包角色授权分组视图模型。</summary>
public sealed class ContentPackRoleRowModel
{
    /// <summary>角色键。</summary>
    public required string Role { get; init; }

    /// <summary>该角色下的条目数。</summary>
    public required int EntryCount { get; init; }

    /// <summary>是否包含可执行 C# 脚本（需要显式安全提示）。</summary>
    public required bool IsScriptRole { get; init; }

    /// <summary>当前登录角色是否已持久化授权该角色。</summary>
    public required bool PersistedAuthorized { get; init; }

    /// <summary>UI 编辑中的待提交授权状态。</summary>
    public bool PendingAuthorized { get; set; }
}

/// <summary>已安装内容包卡片视图模型。</summary>
public sealed class ContentPackCardModel
{
    /// <summary>包 id。</summary>
    public required string PackId { get; init; }

    /// <summary>来源 id。</summary>
    public required string SourceId { get; init; }

    /// <summary>版本号。</summary>
    public required string Version { get; init; }

    /// <summary>短 SHA-256 哈希展示值。</summary>
    public required string ShortSha256 { get; init; }

    /// <summary>是否为官方只读基线包。</summary>
    public required bool IsOfficial { get; init; }

    /// <summary>是否只读（官方包不可卸载/不可改授权）。</summary>
    public required bool IsReadOnly { get; init; }

    /// <summary>包目录绝对路径。</summary>
    public required string DirectoryPath { get; init; }

    /// <summary>完整性校验是否通过。</summary>
    public required bool IntegrityValid { get; init; }

    /// <summary>完整性错误摘要（如有）。</summary>
    public string? IntegrityError { get; init; }

    /// <summary>条目总数。</summary>
    public required int EntryCount { get; init; }

    /// <summary>是否有远端可用更新。</summary>
    public required bool HasUpdate { get; init; }

    /// <summary>可用新版本号。</summary>
    public string? AvailableVersion { get; init; }

    /// <summary>是否包含任意脚本角色。</summary>
    public required bool ContainsScripts { get; init; }

    /// <summary>按角色分组的授权条目。</summary>
    public required IReadOnlyList<ContentPackRoleRowModel> RoleGroups { get; init; }

    /// <summary>当前登录角色已持久授权的角色数量。</summary>
    public int AuthorizedRoleCount { get; init; }

    /// <summary>远程来源追踪记录（如有）。</summary>
    public ContentPackSourceTracking? TrackedSource { get; init; }

    /// <summary>当前卡片是否展开（UI 状态）。</summary>
    public bool Expanded { get; set; }
}

/// <summary>本地稿卡片视图模型。</summary>
public sealed class ContentPackDraftCardModel
{
    /// <summary>草稿 id。</summary>
    public required string DraftId { get; init; }

    /// <summary>基包 id。</summary>
    public required string BasePackId { get; init; }

    /// <summary>基包版本。</summary>
    public required string BaseVersion { get; init; }

    /// <summary>基包短哈希。</summary>
    public required string ShortBaseHash { get; init; }

    /// <summary>草稿状态。</summary>
    public required ContentPackDraftStatus Status { get; init; }

    /// <summary>原始停用原因码。</summary>
    public string? ReasonCode { get; init; }

    /// <summary>本地化停用原因。</summary>
    public string? LocalizedReason { get; init; }

    /// <summary>草稿目录绝对路径。</summary>
    public required string DirectoryPath { get; init; }

    /// <summary>草稿文件总数。</summary>
    public required int FileCount { get; init; }

    /// <summary>在当前基包中依然存在的文件数。</summary>
    public required int CompatibleFileCount { get; init; }

    /// <summary>当前基包中已缺失的草稿文件列表。</summary>
    public required IReadOnlyList<string> MissingFiles { get; init; }

    /// <summary>全部草稿文件是否兼容当前基包。</summary>
    public required bool IsCompatibleWithCurrentBase { get; init; }

    /// <summary>当前是否允许执行显式 Rebase。</summary>
    public required bool CanRebase { get; init; }

    /// <summary>是否包含脚本角色。</summary>
    public required bool ContainsScripts { get; init; }

    /// <summary>可授权角色列表与状态。</summary>
    public required IReadOnlyList<ContentPackRoleRowModel> RoleGroups { get; init; }
}

/// <summary>多源歧义冲突行视图模型。</summary>
public sealed class ContentPackConflictRowModel
{
    /// <summary>副本键。</summary>
    public required string DutyKey { get; init; }

    /// <summary>角色。</summary>
    public required string Role { get; init; }

    /// <summary>变体。</summary>
    public required string Variant { get; init; }

    /// <summary>竞争来源列表。</summary>
    public required IReadOnlyList<string> CandidateSourceIds { get; init; }

    /// <summary>回退原因。</summary>
    public required string FallbackReason { get; init; }

    /// <summary>当前显式选择的来源（为空表示自动回退官方）。</summary>
    public string? SelectedSourceId { get; init; }
}

/// <summary>生效来源摘要行视图模型。</summary>
public sealed class ContentPackEffectiveSourceRowModel
{
    /// <summary>副本键。</summary>
    public required string DutyKey { get; init; }

    /// <summary>角色。</summary>
    public required string Role { get; init; }

    /// <summary>变体。</summary>
    public required string Variant { get; init; }

    /// <summary>来源分类。</summary>
    public required ContentPackOriginKind OriginKind { get; init; }

    /// <summary>来源 id。</summary>
    public required string SourceId { get; init; }

    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
}

/// <summary>
/// 内容包管理页面纯逻辑 ViewModel（零 ImGui 依赖，可完整无头单测）：
/// 仅在快照变更、安装任务状态变更或搜索词变更时重建缓存列表，保证每帧绘制零分配。
/// </summary>
public sealed class ContentPacksViewModel : IDisposable
{
    /// <summary>单页生效来源列表默认最大渲染条数，避免官方 1065 条全量展开拖慢 UI。</summary>
    public const int MaxVisibleEffectiveRows = 120;

    private readonly IContentPackRuntime _runtime;
    private readonly IContentPackInstallService? _installService;
    private readonly ICharacterIdentityProvider? _characterIdentity;
    private readonly Func<string, string> _loc;
    private readonly HashSet<string> _expandedPackIds = new(StringComparer.OrdinalIgnoreCase);

    private string _searchQuery = string.Empty;
    private string _localPathInput = string.Empty;
    private string _remoteUrlInput = string.Empty;
    private string _remoteLabelInput = string.Empty;
    private string? _selectedAuthPackId;
    private bool _initialRepoProbeTriggered;
    private ContentPackInstallJobSnapshot _jobStatus = ContentPackInstallJobSnapshot.Idle;
    private IReadOnlyList<ContentPackCardModel> _installedPacks = [];
    private IReadOnlyList<ContentPackCardModel> _allInstalledPacks = [];
    private IReadOnlyList<ContentPackRepositorySourceSnapshot> _repositorySources = [];
    private IReadOnlyList<ContentPackDraftCardModel> _drafts = [];
    private IReadOnlyList<ContentPackConflictRowModel> _conflicts = [];
    private IReadOnlyList<ContentPackEffectiveSourceRowModel> _effectiveSources = [];
    private int _totalEffectiveSourceCount;
    private ulong _currentContentId;
    private int _tempReplayOverrideCount;
    private bool _hasLegacyLocalFolders;
    private string? _feedbackMessage;
    private bool _feedbackIsError;
    private bool _disposed;

    /// <summary>构造内容包管理视图模型。</summary>
    public ContentPacksViewModel(
        IContentPackRuntime runtime,
        IContentPackInstallService? installService = null,
        ICharacterIdentityProvider? characterIdentity = null,
        Func<string, string>? translator = null)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _installService = installService;
        _characterIdentity = characterIdentity;
        _loc = translator ?? (static key => key);

        _runtime.SnapshotChanged += OnSnapshotChanged;
        if (_installService is not null)
        {
            _installService.JobStatusChanged += OnJobStatusChanged;
            _installService.RepositorySourcesChanged += OnRepositorySourcesChanged;
            _jobStatus = _installService.JobStatus;
        }
        if (_characterIdentity is not null)
            _characterIdentity.CharacterChanged += OnCharacterChanged;

        Rebuild();
    }

    /// <summary>缓存数据变化事件（供 UI 自动化或测试观察）。</summary>
    public event Action? Changed;

    /// <summary>当前登录角色 64 位 ContentId。</summary>
    public ulong CurrentContentId => _currentContentId;

    /// <summary>当前是否处于登出状态（ContentId=0 时禁用所有授权开关）。</summary>
    public bool IsLoggedOut => _currentContentId == 0UL;

    /// <summary>是否允许修改授权。</summary>
    public bool CanAuthorize => !IsLoggedOut;

    /// <summary>当前会话是否存在临时回放覆写。</summary>
    public bool HasTempReplayOverride => _tempReplayOverrideCount > 0;

    /// <summary>当前会话临时回放覆写数量。</summary>
    public int TempReplayOverrideCount => _tempReplayOverrideCount;

    /// <summary>是否检测到未迁移的旧版 <c>Packs/local/duties</c> 或 <c>Packs/local/timeline</c> 目录。</summary>
    public bool HasLegacyLocalFolders => _hasLegacyLocalFolders;

    /// <summary>当前后台安装/更新任务快照。</summary>
    public ContentPackInstallJobSnapshot JobStatus => _jobStatus;

    /// <summary>最近一次同步操作的反馈文案。</summary>
    public string? FeedbackMessage => _feedbackMessage;

    /// <summary>反馈文案是否为错误。</summary>
    public bool FeedbackIsError => _feedbackIsError;

    /// <summary>受管包根目录。</summary>
    public string PacksRoot => _runtime.Lifecycle.PacksRoot;

    /// <summary>搜索关键字（变更时触发缓存重建）。</summary>
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_searchQuery, next, StringComparison.Ordinal))
                return;
            _searchQuery = next;
            Rebuild();
        }
    }

    /// <summary>本地导入路径输入缓冲。</summary>
    public string LocalPathInput
    {
        get => _localPathInput;
        set => _localPathInput = value ?? string.Empty;
    }

    /// <summary>远程安装/索引 URL 输入缓冲。</summary>
    public string RemoteUrlInput
    {
        get => _remoteUrlInput;
        set => _remoteUrlInput = value ?? string.Empty;
    }

    /// <summary>远程配置仓库可选备注名输入缓冲。</summary>
    public string RemoteLabelInput
    {
        get => _remoteLabelInput;
        set => _remoteLabelInput = value ?? string.Empty;
    }

    /// <summary>当前在已安装包卡片中展开角色授权面板的受管包 ID（为空表示收起）。</summary>
    public string? SelectedAuthPackId
    {
        get => _selectedAuthPackId;
        set => _selectedAuthPackId = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>已过滤的已安装包列表（官方只读包置顶）。</summary>
    public IReadOnlyList<ContentPackCardModel> InstalledPacks => _installedPacks;

    /// <summary>当前已配置的第三方配置仓库源快照列表。</summary>
    public IReadOnlyList<ContentPackRepositorySourceSnapshot> RepositorySources => _repositorySources;

    /// <summary>已过滤的本地稿列表。</summary>
    public IReadOnlyList<ContentPackDraftCardModel> Drafts => _drafts;

    /// <summary>已过滤的多源歧义冲突列表。</summary>
    public IReadOnlyList<ContentPackConflictRowModel> Conflicts => _conflicts;

    /// <summary>已过滤的当前生效来源列表（最多 <see cref="MaxVisibleEffectiveRows"/> 条）。</summary>
    public IReadOnlyList<ContentPackEffectiveSourceRowModel> EffectiveSources => _effectiveSources;

    /// <summary>匹配过滤条件的生效来源总数。</summary>
    public int TotalEffectiveSourceCount => _totalEffectiveSourceCount;

    /// <summary>判断角色或授权作用域是否属于可执行 C# 脚本权限（<c>overworldScript</c> 仅官方包可用，不作为第三方授权项）。</summary>
    public static bool IsScriptRole(string role) => role is
        ContentPackRoles.EncounterScript or
        ContentPackRoles.FlowScript or
        ContentPackAuthorizationScopes.JobAxisScripts;

    /// <summary>重建全部缓存展示模型。</summary>
    public void Rebuild()
    {
        if (_disposed)
            return;

        var snapshot = _runtime.Current;
        var lifecycle = _runtime.Lifecycle;
        _currentContentId = _characterIdentity?.CurrentContentId ?? snapshot.CharacterContentId;
        _tempReplayOverrideCount = lifecycle.ListTemporaryOverrides().Count;
        _hasLegacyLocalFolders = LegacyLocalPacksMigration.HasLegacyLocalFolders(lifecycle.PacksRoot);
        if (_installService is not null)
            _jobStatus = _installService.JobStatus;

        var query = _searchQuery.Trim();
        _allInstalledPacks = BuildInstalledPackModels(snapshot, lifecycle);
        _installedPacks = query.Length == 0
            ? _allInstalledPacks
            : _allInstalledPacks.Where(p => MatchesQuery(query, p.PackId, p.SourceId, p.Version, p.TrackedSource?.IndexUrl)).ToArray();
        _repositorySources = _installService?.RepositorySources ?? [];
        if (_selectedAuthPackId is not null && FindVisiblePack(_selectedAuthPackId) is null)
            _selectedAuthPackId = null;
        _drafts = BuildDraftModels(snapshot, lifecycle, query);
        _conflicts = BuildConflictModels(_runtime, snapshot, query);
        (_effectiveSources, _totalEffectiveSourceCount) = BuildEffectiveSourceModels(snapshot, query);

        Changed?.Invoke();
    }

    /// <summary>按包 ID 查找已安装卡片模型（未命中返回 null）。</summary>
    public ContentPackCardModel? FindInstalledPack(string packId) => FindPack(_allInstalledPacks, packId);

    internal ContentPackCardModel? FindVisiblePack(string packId) => FindPack(_installedPacks, packId);

    private static ContentPackCardModel? FindPack(IReadOnlyList<ContentPackCardModel> packs, string packId)
    {
        for (var i = 0; i < packs.Count; i++)
        {
            if (string.Equals(packs[i].PackId, packId, StringComparison.OrdinalIgnoreCase))
                return packs[i];
        }

        return null;
    }

    /// <summary>在管理页首次打开时触发已配置仓库源的按需探查（无已配置源时不发起网络请求）。</summary>
    public void EnsureInitialRepositoryProbe()
    {
        if (_initialRepoProbeTriggered || _installService is null)
            return;

        _initialRepoProbeTriggered = true;
        if (_installService.RepositorySources.Count > 0)
            _installService.ProbeAllRepositorySources();
    }

    /// <summary>添加配置仓库源并立即探查；若输入为直链 .zip 归档则直接触发远程安装。</summary>
    public bool AddRepositoryOrInstallArchive(string? url = null, string? label = null)
    {
        var target = (url ?? _remoteUrlInput).Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            SetFeedback(_loc("content_packs.empty_remote_url"), isError: true);
            return false;
        }

        if (_installService is null)
        {
            SetFeedback("install service unavailable", isError: true);
            return false;
        }

        if (target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            _remoteUrlInput = string.Empty;
            _remoteLabelInput = string.Empty;
            _ = InstallRemoteAsync(target);
            return true;
        }

        var displayLabel = (label ?? _remoteLabelInput).Trim();
        if (!_installService.TryAddRepositorySource(target, displayLabel, out var error))
        {
            var feedback = string.Equals(error, "Repository URL is already configured.", StringComparison.Ordinal)
                ? _loc("content_packs.feedback_repo_exists")
                : (error ?? "invalid repository URL");
            SetFeedback(feedback, isError: true);
            return false;
        }

        _remoteUrlInput = string.Empty;
        _remoteLabelInput = string.Empty;
        SetFeedback(string.Format(_loc("content_packs.feedback_repo_added"), string.IsNullOrWhiteSpace(displayLabel) ? target : displayLabel), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>移除指定配置仓库源（不删除已安装的配置包）。</summary>
    public bool RemoveRepositorySource(string indexUrl)
    {
        if (_installService is null || !_installService.RemoveRepositorySource(indexUrl))
            return false;

        SetFeedback(string.Format(_loc("content_packs.feedback_repo_removed"), indexUrl), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>触发单个配置仓库源的后台清单探查。</summary>
    public void ProbeRepositorySource(string indexUrl) => _installService?.ProbeRepositorySource(indexUrl);

    /// <summary>触发全部配置仓库源的后台清单探查。</summary>
    public void ProbeAllRepositorySources() => _installService?.ProbeAllRepositorySources();

    /// <summary>从指定已探查配置仓库源下载并安装单个配置包。</summary>
    public ContextFreeTask<ContentPackInstallResult> InstallFromRepositoryAsync(string indexUrl, string packId, CancellationToken ct = default)
    {
        if (_installService is null)
            return Task.FromResult(new ContentPackInstallResult(false, packId, null, null, "install service unavailable", false));

        return _installService.InstallPackFromRepositoryAsync(indexUrl, packId, ct);
    }

    /// <summary>记录某受管包卡片的展开状态。</summary>
    public void SetPackExpanded(string packId, bool expanded)
    {
        if (expanded)
            _expandedPackIds.Add(packId);
        else
            _expandedPackIds.Remove(packId);
    }

    /// <summary>清除当前会话全部临时回放覆写。</summary>
    public void ClearTemporaryReplayOverrides()
    {
        _runtime.Lifecycle.ClearTemporaryReplayOverrides();
        Rebuild();
    }

    /// <summary>刷新快照与视图模型。</summary>
    public void Refresh()
    {
        _runtime.Refresh(ContentPackChangeReason.ManualRefresh);
        Rebuild();
    }

    /// <summary>应用指定受管包的当前角色勾选授权。</summary>
    public bool ApplyPackAuthorizations(string packId, IEnumerable<string> selectedRoles)
    {
        if (IsLoggedOut || string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            return false;

        var roles = selectedRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).ToArray();
        if (roles.Length == 0)
        {
            _runtime.Lifecycle.RevokePack(packId, _currentContentId);
            SetFeedback(string.Format(_loc("content_packs.feedback_auth_revoked"), packId), isError: false);
            Rebuild();
            return true;
        }

        var record = _runtime.Lifecycle.AuthorizePack(packId, roles, _currentContentId);
        if (record is null)
        {
            SetFeedback(string.Format(_loc("content_packs.feedback_auth_failed"), packId), isError: true);
            return false;
        }

        SetFeedback(string.Format(_loc("content_packs.feedback_auth_applied"), packId), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>撤销当前角色对指定受管包的全部授权。</summary>
    public bool RevokeAllPackAuthorizations(string packId)
    {
        if (IsLoggedOut || string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            return false;

        _runtime.Lifecycle.RevokePack(packId, _currentContentId);
        SetFeedback(string.Format(_loc("content_packs.feedback_auth_revoked"), packId), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>卸载受管包（保留本地稿）。</summary>
    public bool UninstallPack(string packId)
    {
        if (string.Equals(packId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            return false;

        var ok = _runtime.Lifecycle.UninstallPack(packId);
        if (ok)
        {
            _installService?.RemoveTrackedSource(packId);
            if (string.Equals(_selectedAuthPackId, packId, StringComparison.OrdinalIgnoreCase))
                _selectedAuthPackId = null;
            SetFeedback(string.Format(_loc("content_packs.feedback_uninstalled"), packId), isError: false);
        }
        else
        {
            SetFeedback(string.Format(_loc("content_packs.feedback_uninstall_failed"), packId), isError: true);
        }

        Rebuild();
        return ok;
    }

    /// <summary>应用本地稿角色授权。</summary>
    public bool ApplyDraftAuthorizations(string draftId, IEnumerable<string> selectedRoles)
    {
        if (IsLoggedOut)
            return false;

        var roles = selectedRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).ToArray();
        if (roles.Length == 0)
        {
            _runtime.Lifecycle.RevokePack(draftId, _currentContentId);
            SetFeedback(string.Format(_loc("content_packs.feedback_auth_revoked"), draftId), isError: false);
            Rebuild();
            return true;
        }

        var record = _runtime.Lifecycle.AuthorizeDraft(draftId, roles, _currentContentId);
        if (record is null)
            return false;

        SetFeedback(string.Format(_loc("content_packs.feedback_auth_applied"), draftId), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>显式将本地稿重新绑定至基包当前版本并清空旧授权。</summary>
    public bool RebaseDraft(string draftId)
    {
        var state = _runtime.Lifecycle.RebaseLocalDraft(draftId, _currentContentId);
        if (state is null)
        {
            SetFeedback(string.Format(_loc("content_packs.feedback_rebase_failed"), draftId), isError: true);
            return false;
        }

        SetFeedback(string.Format(_loc("content_packs.feedback_rebased"), draftId), isError: false);
        Rebuild();
        return true;
    }

    /// <summary>删除指定本地稿。</summary>
    public bool DeleteDraft(string draftId)
    {
        var ok = _runtime.Lifecycle.DeleteLocalDraft(draftId);
        if (ok)
            SetFeedback(string.Format(_loc("content_packs.feedback_deleted_draft"), draftId), isError: false);
        else
            SetFeedback(string.Format(_loc("content_packs.feedback_delete_draft_failed"), draftId), isError: true);

        Rebuild();
        return ok;
    }

    /// <summary>显式指定某个冲突键的首选来源（传 null 或空串则恢复自动回退官方）。</summary>
    public void SelectSource(string dutyKey, string role, string variant, string? sourceId)
    {
        _runtime.SelectSource(dutyKey, role, variant, sourceId);
        Rebuild();
    }

    /// <summary>触发本地包导入。</summary>
    public ContextFreeTask<ContentPackInstallResult> ImportLocalAsync(string? path = null, CancellationToken ct = default)
    {
        var target = (path ?? _localPathInput).Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            SetFeedback(_loc("content_packs.empty_local_path"), isError: true);
            return Task.FromResult(new ContentPackInstallResult(false, string.Empty, null, null, "local path is empty", false));
        }

        if (_installService is null)
            return Task.FromResult(new ContentPackInstallResult(false, string.Empty, null, null, "install service unavailable", false));

        return _installService.InstallFromLocalPathAsync(target, ct);
    }

    /// <summary>触发远程安装（若 URL 指向索引则拉取并安装索引内首个包，否则直接作为归档 URL 安装）。</summary>
    public async ContextFreeTask<ContentPackInstallResult> InstallRemoteAsync(string? url = null, CancellationToken ct = default)
    {
        var target = (url ?? _remoteUrlInput).Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            SetFeedback(_loc("content_packs.empty_remote_url"), isError: true);
            return new ContentPackInstallResult(false, string.Empty, null, null, "remote URL is empty", false);
        }

        if (_installService is null)
            return new ContentPackInstallResult(false, string.Empty, null, null, "install service unavailable", false);

        if (target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return await _installService.InstallFromRemoteArchiveAsync(target, null, null, null, null, ct);

        var indexResult = await _installService.FetchRemoteIndexAsync(target, etag: null, ct);
        if (!indexResult.Succeeded || indexResult.Index is null)
        {
            SetFeedback(string.Format(_loc("content_packs.feedback_remote_index_not_found"), indexResult.Error ?? "unknown"), isError: true);
            return new ContentPackInstallResult(false, string.Empty, null, null, indexResult.Error ?? "failed to fetch remote index", false);
        }

        if (indexResult.Index.Packs.Count == 0)
        {
            SetFeedback(_loc("content_packs.feedback_remote_no_pack"), isError: true);
            return new ContentPackInstallResult(false, string.Empty, null, null, "remote index contains no packs", false);
        }

        var first = indexResult.Index.Packs[0];
        return await _installService.InstallFromRemoteArchiveAsync(
            first.ArchiveUrl,
            first.ArchiveSha256,
            indexResult.Index.SourceId,
            first.PackManifestSha256,
            target,
            ct);
    }

    /// <summary>触发远程更新检查。</summary>
    public ContextFreeTask<ContentPackUpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        if (_installService is null)
            return Task.FromResult(new ContentPackUpdateCheckResult(false, [], ["install service unavailable"]));

        var tracked = _installService.ListTrackedSources();
        foreach (var source in _installService.RepositorySources)
        {
            if (source.IsTrustRepository || !tracked.Any(item => item.IndexUrl is { } url
                    && RepositorySourceArbiter.SameIndex(url, source.Url)))
                _installService.ProbeRepositorySource(source.Url);
        }

        return _installService.CheckForUpdatesAsync(ct);
    }

    /// <summary>触发指定受管包更新。</summary>
    public ContextFreeTask<ContentPackInstallResult> UpdatePackAsync(string packId, CancellationToken ct = default)
    {
        if (_installService is null)
            return Task.FromResult(new ContentPackInstallResult(false, packId, null, null, "install service unavailable", false));

        return _installService.UpdateInstalledPackAsync(packId, ct);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _runtime.SnapshotChanged -= OnSnapshotChanged;
        if (_installService is not null)
        {
            _installService.JobStatusChanged -= OnJobStatusChanged;
            _installService.RepositorySourcesChanged -= OnRepositorySourcesChanged;
        }
        if (_characterIdentity is not null)
            _characterIdentity.CharacterChanged -= OnCharacterChanged;
    }

    private IReadOnlyList<ContentPackCardModel> BuildInstalledPackModels(
        ContentPackRuntimeSnapshot snapshot,
        ContentPackLifecycleService lifecycle)
    {
        var list = new List<ContentPackCardModel>();
        var updates = _installService?.AvailableUpdates;

        // 官方只读包置顶（严禁访问 OfficialResolver.Entries，避免打开管理页触发全部 L1/L2 读盘）
        if (snapshot.OfficialPackDirectory is { } officialDir)
        {
            var manifest = Path.Combine(officialDir, "pack.json");
            var shortHash = File.Exists(manifest) ? ShortHash(ContentPackPathPolicy.Sha256File(manifest)) : "-";
            var officialVersion = TryReadVersion(manifest) ?? "-";
            var officialStaticCount = snapshot.AllEntries.Count(e => e.OriginKind == ContentPackOriginKind.Official);
            var officialResolver = snapshot.OfficialResolver;
            var officialEntryCount = officialResolver is { } r
                ? r.DutyIndexes.Sum(d => d.EntryCount) + r.DutyBuckets.Sum(b => b.EntryCount) + r.DeclaredJobShardCount + officialStaticCount
                : officialStaticCount;
            var officialContainsScripts = officialResolver is { } rr
                && (rr.DutyIndexes.Any(d => d.Roles.Any(IsScriptRole))
                    || rr.DutyBuckets.Any(b => b.Roles.Any(r => IsScriptRole(r) || string.Equals(r, ContentPackRoles.OverworldScript, StringComparison.Ordinal))));
            var officialCard = new ContentPackCardModel
            {
                PackId = OfficialPackTrustAnchor.OfficialPackId,
                SourceId = OfficialPackTrustAnchor.OfficialPackId,
                Version = officialVersion,
                ShortSha256 = shortHash,
                IsOfficial = true,
                IsReadOnly = true,
                DirectoryPath = officialDir,
                IntegrityValid = officialResolver is { } res
                    ? res.LoadIssues.Count == 0
                    : snapshot.LoadIssues.Count == 0,
                IntegrityError = officialResolver is { LoadIssues.Count: > 0 } errResolver ? errResolver.LoadIssues[0].Format() : null,
                EntryCount = officialEntryCount,
                HasUpdate = false,
                AvailableVersion = null,
                ContainsScripts = officialContainsScripts,
                RoleGroups = [],
                TrackedSource = null,
                Expanded = false,
            };
            list.Add(officialCard);
        }

        // 受管包列表
        foreach (var packId in lifecycle.ListInstalledPacks())
        {
            var packDir = lifecycle.ManagedPackDirectory(packId);
            var validation = ContentPackValidator.Validate(packDir, new ContentPackRoots(packDir));
            var valid = validation.IsValid && !OfficialPackTrustAnchor.ClaimsOfficialIdentity(validation.PackId, validation.Origin);
            var error = !validation.IsValid
                ? validation.Issues[0].Format()
                : OfficialPackTrustAnchor.ClaimsOfficialIdentity(validation.PackId, validation.Origin)
                    ? _loc("content_packs.integrity_spoofed_official")
                    : null;

            var manifest = Path.Combine(packDir, "pack.json");
            var shortHash = File.Exists(manifest) ? ShortHash(ContentPackPathPolicy.Sha256File(manifest)) : "-";
            var sourceId = validation.SourceId ?? packId;
            var version = validation.Version ?? "-";
            var tracked = _installService?.GetTrackedSource(packId);
            ContentPackUpdateInfo? update = null;
            updates?.TryGetValue(packId, out update);

            var roleGroups = BuildPackRoleGroups(packId, validation.Entries, lifecycle, _currentContentId);
            list.Add(new ContentPackCardModel
            {
                PackId = packId,
                SourceId = sourceId,
                Version = version,
                ShortSha256 = shortHash,
                IsOfficial = false,
                IsReadOnly = false,
                DirectoryPath = packDir,
                IntegrityValid = valid,
                IntegrityError = error,
                EntryCount = validation.Entries.Count,
                HasUpdate = update is not null,
                AvailableVersion = update?.AvailableVersion,
                ContainsScripts = roleGroups.Any(g => g.IsScriptRole),
                RoleGroups = roleGroups,
                AuthorizedRoleCount = roleGroups.Count(g => g.PersistedAuthorized),
                TrackedSource = tracked,
                Expanded = _expandedPackIds.Contains(packId),
            });
        }

        return list;
    }

    private static IReadOnlyList<ContentPackRoleRowModel> BuildPackRoleGroups(
        string packId,
        IReadOnlyList<ContentPackEntry> entries,
        ContentPackLifecycleService lifecycle,
        ulong characterContentId)
    {
        if (entries.Count == 0)
            return [];

        var groups = new List<ContentPackRoleRowModel>();
        var foldedJobScriptCount = 0;

        foreach (var g in entries
            .Where(e => !string.Equals(e.Role, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.Role, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (string.Equals(g.Key, ContentPackRoles.JobAxis, StringComparison.Ordinal))
            {
                foreach (var entry in g)
                    foldedJobScriptCount += entry.Files.Count;
            }

            var auth = characterContentId != 0UL && lifecycle.IsRoleAuthorized(packId, g.Key, characterContentId);
            groups.Add(new ContentPackRoleRowModel
            {
                Role = g.Key,
                EntryCount = g.Count(),
                IsScriptRole = IsScriptRole(g.Key),
                PersistedAuthorized = auth,
                PendingAuthorized = auth,
            });
        }

        // Pack v2 中 jobAxis.files[] 的 C# 阶段脚本使用独立 jobAxisScripts 授权作用域，严禁与 jobAxis JSON 混淆。
        if (foldedJobScriptCount > 0)
        {
            var scriptAuth = characterContentId != 0UL
                             && lifecycle.IsRoleAuthorized(packId, ContentPackAuthorizationScopes.JobAxisScripts, characterContentId);
            groups.Add(new ContentPackRoleRowModel
            {
                Role = ContentPackAuthorizationScopes.JobAxisScripts,
                EntryCount = foldedJobScriptCount,
                IsScriptRole = true,
                PersistedAuthorized = scriptAuth,
                PendingAuthorized = scriptAuth,
            });
            groups.Sort(static (a, b) => string.Compare(a.Role, b.Role, StringComparison.Ordinal));
        }

        return groups;
    }

    private IReadOnlyList<ContentPackDraftCardModel> BuildDraftModels(
        ContentPackRuntimeSnapshot snapshot,
        ContentPackLifecycleService lifecycle,
        string query)
    {
        var list = new List<ContentPackDraftCardModel>();
        foreach (var state in lifecycle.ListDraftStates())
        {
            if (!MatchesQuery(query, state.DraftId, state.BasePackId, state.BaseVersion, state.Reason))
                continue;

            var baseDir = ResolveBasePackDirectory(state.BasePackId, lifecycle);
            var missing = new List<string>();
            var roleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var file in state.Files)
            {
                var existsInBase = baseDir is not null && BasePackContainsFile(baseDir, file.Root, file.Path);
                if (!existsInBase)
                    missing.Add($"{file.Root}:{file.Path}");

                var matchedRole = ResolveRoleForDraftFile(snapshot, file);
                if (matchedRole is not null
                    && !string.Equals(matchedRole, ContentPackRoles.OverworldScript, StringComparison.OrdinalIgnoreCase))
                {
                    roleCounts[matchedRole] = roleCounts.TryGetValue(matchedRole, out var c) ? c + 1 : 1;
                }
            }

            if (roleCounts.Count == 0 && state.Files.Count > 0)
                roleCounts[ContentPackRoles.Strategy] = state.Files.Count;

            var roleGroups = roleCounts
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv =>
                {
                    var auth = _currentContentId != 0UL
                               && state.Status == ContentPackDraftStatus.Active
                               && lifecycle.IsDraftRoleAuthorized(state.DraftId, kv.Key, _currentContentId);
                    return new ContentPackRoleRowModel
                    {
                        Role = kv.Key,
                        EntryCount = kv.Value,
                        IsScriptRole = IsScriptRole(kv.Key),
                        PersistedAuthorized = auth,
                        PendingAuthorized = auth,
                    };
                })
                .ToArray();

            var compatibleCount = state.Files.Count - missing.Count;
            var allCompatible = missing.Count == 0 && baseDir is not null;
            var localizedReason = state.Status == ContentPackDraftStatus.Active
                ? null
                : state.Reason switch
                {
                    "base-pack-missing" => _loc("content_packs.draft_reason_base_missing"),
                    "base-pack-changed" => _loc("content_packs.draft_reason_base_changed"),
                    _ => _loc("content_packs.draft_reason_unknown"),
                };

            list.Add(new ContentPackDraftCardModel
            {
                DraftId = state.DraftId,
                BasePackId = state.BasePackId,
                BaseVersion = state.BaseVersion,
                ShortBaseHash = ShortHash(state.BaseHash),
                Status = state.Status,
                ReasonCode = state.Reason,
                LocalizedReason = localizedReason,
                DirectoryPath = Path.Combine(lifecycle.LocalDraftsRoot, state.DraftId),
                FileCount = state.Files.Count,
                CompatibleFileCount = compatibleCount,
                MissingFiles = missing,
                IsCompatibleWithCurrentBase = allCompatible,
                CanRebase = allCompatible && state.Status == ContentPackDraftStatus.Disabled,
                ContainsScripts = roleGroups.Any(g => g.IsScriptRole),
                RoleGroups = roleGroups,
            });
        }

        return list;
    }

    private static IReadOnlyList<ContentPackConflictRowModel> BuildConflictModels(
        IContentPackRuntime runtime,
        ContentPackRuntimeSnapshot snapshot,
        string query)
    {
        if (snapshot.AmbiguousSources.Count == 0)
            return [];

        var rtService = runtime as ContentPackRuntimeService;
        var list = new List<ContentPackConflictRowModel>(snapshot.AmbiguousSources.Count);
        foreach (var conflict in snapshot.AmbiguousSources)
        {
            if (!MatchesQuery(query, conflict.DutyKey, conflict.Role, conflict.Variant, string.Join(' ', conflict.CandidateSourceIds)))
                continue;

            var explicitSource = rtService?.GetSelectedSource(conflict.DutyKey, conflict.Role, conflict.Variant);
            list.Add(new ContentPackConflictRowModel
            {
                DutyKey = conflict.DutyKey,
                Role = conflict.Role,
                Variant = conflict.Variant,
                CandidateSourceIds = conflict.CandidateSourceIds,
                FallbackReason = conflict.FallbackReason,
                SelectedSourceId = explicitSource,
            });
        }

        return list;
    }

    private static (IReadOnlyList<ContentPackEffectiveSourceRowModel> Rows, int Total) BuildEffectiveSourceModels(
        ContentPackRuntimeSnapshot snapshot,
        string query)
    {
        var matches = new List<ContentPackEffectiveSourceRowModel>();
        // 非官方覆写优先排在前面，便于快速定位真正覆盖官方的来源
        foreach (var entry in snapshot.AllEntries.OrderByDescending(e => e.OriginKind != ContentPackOriginKind.Official))
        {
            if (!MatchesQuery(query, entry.DutyKey, entry.Role, entry.Variant, entry.SourceId, entry.PackId))
                continue;

            matches.Add(new ContentPackEffectiveSourceRowModel
            {
                DutyKey = entry.DutyKey,
                Role = entry.Role,
                Variant = entry.Variant,
                OriginKind = entry.OriginKind,
                SourceId = entry.SourceId,
                PackId = entry.PackId,
            });
        }

        var total = matches.Count;
        if (total > MaxVisibleEffectiveRows)
            return (matches.Take(MaxVisibleEffectiveRows).ToArray(), total);

        return (matches, total);
    }

    private static string? ResolveBasePackDirectory(string basePackId, ContentPackLifecycleService lifecycle)
    {
        if (string.Equals(basePackId, OfficialPackTrustAnchor.OfficialPackId, StringComparison.OrdinalIgnoreCase))
            return lifecycle.TrustedOfficialPackDirectory;

        var dir = lifecycle.ManagedPackDirectory(basePackId);
        return Directory.Exists(dir) && File.Exists(Path.Combine(dir, "pack.json")) ? dir : null;
    }

    private static string? ResolveRoleForDraftFile(ContentPackRuntimeSnapshot snapshot, ContentPackDraftFile file)
    {
        foreach (var entry in snapshot.AllEntries)
        {
            if (string.Equals(entry.RootAlias, file.Root, StringComparison.Ordinal)
                && string.Equals(entry.RelativePath, file.Path, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Role;
            }
        }

        var lower = file.Path.ToLowerInvariant();
        if (lower.Contains("flow-scripts/", StringComparison.Ordinal) || lower.EndsWith("flow-script.cs", StringComparison.Ordinal))
            return ContentPackRoles.FlowScript;
        if (lower.Contains("flows/", StringComparison.Ordinal) || lower.EndsWith("/flow.json", StringComparison.Ordinal))
            return ContentPackRoles.Flow;
        if (lower.Contains("strategies/", StringComparison.Ordinal) || lower.EndsWith("/strategies.json", StringComparison.Ordinal))
            return ContentPackRoles.Strategy;
        if (lower.Contains("waymarks/", StringComparison.Ordinal) || lower.EndsWith("/waymarks.json", StringComparison.Ordinal))
            return ContentPackRoles.Waymark;
        if (lower.Contains("encounters/", StringComparison.Ordinal) || lower.EndsWith("/encounter.json", StringComparison.Ordinal) || lower.EndsWith(".encounter.json", StringComparison.Ordinal))
            return ContentPackRoles.EncounterAxis;
        if (lower.EndsWith(".job.json", StringComparison.Ordinal))
            return ContentPackRoles.JobAxis;
        if (lower.Contains("/timeline/", StringComparison.Ordinal) && lower.EndsWith(".cs", StringComparison.Ordinal))
            return ContentPackAuthorizationScopes.JobAxisScripts;
        if (lower.Contains("/scripts/", StringComparison.Ordinal) && lower.EndsWith(".cs", StringComparison.Ordinal))
            return lower.StartsWith("global/overworld/", StringComparison.Ordinal) ? ContentPackRoles.OverworldScript : ContentPackRoles.EncounterScript;
        return null;
    }

    private static bool BasePackContainsFile(string baseDir, string rootAlias, string relativePath)
        => ContentPackLifecycleService.BasePackContainsFile(baseDir, rootAlias, relativePath);

    private static string? TryReadVersion(string manifestPath)
    {
        try
        {
            if (!File.Exists(manifestPath))
                return null;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestPath));
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("version", out var v)
                   && v.ValueKind == System.Text.Json.JsonValueKind.String
                ? v.GetString()
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            BoundaryDiagnostics.Record(ex);
            return null;
        }
    }

    private static string ShortHash(string? sha256)
    {
        if (string.IsNullOrEmpty(sha256))
            return "-";
        return sha256.Length <= 12 ? sha256 : sha256[..12];
    }

    private static bool MatchesQuery(string query, params string?[] fields)
    {
        if (string.IsNullOrEmpty(query))
            return true;

        foreach (var field in fields)
        {
            if (!string.IsNullOrEmpty(field) && field.Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void SetFeedback(string message, bool isError)
    {
        _feedbackMessage = message;
        _feedbackIsError = isError;
    }

    private void OnSnapshotChanged(ContentPackRuntimeSnapshot snapshot, ContentPackChangeReason reason)
    {
        if (!_disposed)
            Rebuild();
    }

    private void OnJobStatusChanged(ContentPackInstallJobSnapshot snapshot)
    {
        if (_disposed)
            return;
        _jobStatus = snapshot;
        if (snapshot.State is ContentPackInstallJobState.Succeeded or ContentPackInstallJobState.Failed)
            Rebuild();
        else
            Changed?.Invoke();
    }

    private void OnRepositorySourcesChanged()
    {
        if (!_disposed)
            Rebuild();
    }

    private void OnCharacterChanged(ulong oldContentId, ulong newContentId)
    {
        if (!_disposed && oldContentId != newContentId)
            Rebuild();
    }
}
