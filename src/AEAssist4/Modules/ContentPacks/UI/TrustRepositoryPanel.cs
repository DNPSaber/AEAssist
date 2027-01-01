using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ContentPacks.UI;

// Trust-specific package controls shared by both repository tabs.
internal sealed class TrustRepositoryPanel(
    DutyFlowRepositoryService? repositoryService,
    IClock clock,
    RuntimePathLayout? pathLayout,
    IContentPackInstallService? installer)
{
    private Card _repoToolbarCard = null!;
    private Card _repoAddCard = null!;
    private Card _repoInstalledCard = null!;
    private Card _repoSourcesCard = null!;

    private string _repoUrlInput = string.Empty;
    private string _repoLabelInput = string.Empty;
    private string _repoPackageSearch = string.Empty;
    private string? _repoAddError;
    private string? _repoOpenDirError;
    private bool _repoInitialProbeTriggered;
    private bool _officialFlowKeysLoaded;
    private readonly HashSet<uint> _officialFlowTerritories = [];
    private readonly HashSet<string> _officialFlowDutyKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _repoRemoveSourceDangerStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _repoUninstallPkgDangerStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DutyFlowRepositoryPackage> _filteredRepoPackages = [];
    private readonly List<DutyFlowInstalledPackageInfo> _sortedInstalledPackages = [];

    internal void InitializeRepositoryTabCards()
    {
        _repoToolbarCard = new Card { Id = "dutyflow_repo_toolbar_card", ContentsAction = DrawRepoToolbarCardContent };
        _repoAddCard = new Card { Id = "dutyflow_repo_add_card", ContentsAction = DrawRepoAddCardContent };
        _repoInstalledCard = new Card { Id = "dutyflow_repo_installed_card", ContentsAction = DrawRepoInstalledCardContent };
        _repoSourcesCard = new Card { Id = "dutyflow_repo_sources_card", ContentsAction = DrawRepoSourcesCardContent };
    }

    internal void DrawRepositoriesTabContent()
    {
        if (repositoryService is null)
        {
            UiBanner.Warning(App.Loc("dutyflow.repo_service_unavailable")); // 第三方配置仓库服务当前不可用。
            return;
        }

        if (!_repoInitialProbeTriggered)
        {
            _repoInitialProbeTriggered = true;
            repositoryService.ProbeAllSources();
        }

        EnsureOfficialFlowKeysLoaded();

        _repoToolbarCard.Draw();
        _repoAddCard.Draw();
        _repoInstalledCard.Draw();
        _repoSourcesCard.Draw();
    }

    private void DrawRepoToolbarCardContent()
    {
        var repoService = repositoryService!;
        var accent = UiColors.Accent();

        RepositoryUiPrimitives.DrawSectionHeader(App.Loc("dutyflow.tab_repositories")); // 配置仓库
        RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("dutyflow.repo_root", repoService.ReposRootDirectory)); // 仓库目录：{0}

        UiLayout.Spacer();
        if (IslandButton.Draw("##df-repo-refresh-all", App.Loc("dutyflow.repo_refresh_all"), IslandButtonKind.Bordered, accent)) // 全部刷新
            repoService.ProbeAllSources();

        UiLayout.SameLine();
        if (IslandButton.Draw("##df-repo-open-dir", App.Loc("dutyflow.repo_open_dir"), IslandButtonKind.Bordered, accent)) // 打开仓库目录
            _ = RepositoryUiPrimitives.TryOpenDirectory(repoService.ReposRootDirectory, out _repoOpenDirError);

        if (!string.IsNullOrWhiteSpace(_repoOpenDirError))
        {
            UiLayout.Spacer();
            UiBanner.Error(_repoOpenDirError);
        }

        UiLayout.Spacer();
        RepositoryUiPrimitives.DrawSearchBox("##df-repo-search", App.Loc("dutyflow.repo_search_hint"), ref _repoPackageSearch); // 搜索配置包、副本或资料片…
    }

    private void DrawRepoAddCardContent()
    {
        var accent = UiColors.Accent();

        RepositoryUiPrimitives.DrawSectionHeader(SettingSearch.Label("dutyflow.repo_add_title")); // 添加第三方配置仓库

        var urlLabel = App.Loc("dutyflow.repo_url_label"); // 仓库地址
        using (UiLayout.WithLabeledItemWidth(360f, urlLabel))
            _ = UiInput.Text(urlLabel + "##DfTrustRepoUrl", ref _repoUrlInput, 512);
        UiTooltip.ForLast(App.Loc("dutyflow.repo_url_hint")); // 支持 GitHub、Gitee 仓库地址或直链 trust-repo.json

        var nameLabel = App.Loc("dutyflow.repo_name_label"); // 备注名（可选）
        using (UiLayout.WithLabeledItemWidth(240f, nameLabel))
            _ = UiInput.Text(nameLabel + "##DfTrustRepoLabel", ref _repoLabelInput, 64);

        UiLayout.Spacer();
        if (IslandButton.Draw("##df-repo-add-btn", App.Loc("dutyflow.repo_add_btn"), IslandButtonKind.Primary, accent)) // 添加并探查
        {
            var added = TryAddTrustSource(_repoUrlInput, _repoLabelInput, out var error);
            if (added)
            {
                _repoUrlInput = string.Empty;
                _repoLabelInput = string.Empty;
                _repoAddError = null;
            }
            else
            {
                _repoAddError = error;
            }
        }

        if (!string.IsNullOrWhiteSpace(_repoAddError))
        {
            UiLayout.Spacer();
            UiBanner.Error(_repoAddError);
        }
    }

    private bool TryAddTrustSource(string input, string label, out string? error)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(input, out var location, out error))
            return false;

        if (installer?.RepositorySources.Any(s =>
            string.Equals(s.Url, location!.NormalizedInputUrl, StringComparison.OrdinalIgnoreCase)) == true)
        {
            error = App.Loc("content_packs.feedback_repo_exists");
            return false;
        }

        return repositoryService!.AddSource(input, label, out error);
    }

    internal void DrawInstalled(string query)
    {
        if (repositoryService?.Snapshot.InstalledByPackageId.Count is not > 0)
            return;

        EnsureOfficialFlowKeysLoaded();
        UiLayout.Divider();
        DrawInstalledPackages(query);
    }

    internal bool DrawSource(string url, string query)
    {
        if (repositoryService is null)
            return false;

        EnsureOfficialFlowKeysLoaded();
        var snapshot = repositoryService.Snapshot;
        foreach (var source in snapshot.Sources)
        {
            if (string.Equals(source.Url, url, StringComparison.OrdinalIgnoreCase))
                return DrawRepoSourceSection(source, snapshot, query);
        }

        return false;
    }

    private void DrawRepoInstalledCardContent() => DrawInstalledPackages(_repoPackageSearch.Trim());

    private void DrawInstalledPackages(string query)
    {
        var repoService = repositoryService!;
        var snapshot = repoService.Snapshot;
        var accent = UiColors.Accent();

        RepositoryUiPrimitives.DrawSectionHeader(
            SettingSearch.Label("dutyflow.repo_installed_card"), // 已安装的配置包
            App.Loc("dutyflow.repo_installed_count_badge", snapshot.InstalledByPackageId.Count)); // {0} 个

        _sortedInstalledPackages.Clear();
        foreach (var pkg in snapshot.InstalledByPackageId.Values)
        {
            if (query.Length > 0 && !InstalledPackageMatchesQuery(pkg, query))
                continue;
            _sortedInstalledPackages.Add(pkg);
        }

        if (_sortedInstalledPackages.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(snapshot.InstalledByPackageId.Count == 0
                ? App.Loc("dutyflow.repo_installed_empty") // 尚未安装第三方配置包
                : App.Loc("dutyflow.repo_no_matches")); // 没有匹配搜索条件的配置包
            return;
        }

        _sortedInstalledPackages.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.PackageId, b.PackageId));

        using var table = ImRaii.Table("##DfRepoInstalledTable", 5, RepositoryUiPrimitives.PackageTableFlags);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_package")); // 配置包
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_contents")); // 内容
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_version")); // 版本
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_enabled")); // 启用
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_actions")); // 操作
        ImGui.TableHeadersRow();

        for (var i = 0; i < _sortedInstalledPackages.Count; i++)
        {
            var pkg = _sortedInstalledPackages[i];
            var op = snapshot.OperationsByPackageId.TryGetValue(pkg.PackageId, out var opStatus) ? opStatus : null;
            var busy = IsPackageOperationBusy(op);

            using var rowScope = ImRaii.PushId($"inst_{pkg.PackageId}");
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            UiText.Label(pkg.DisplayName);
            if (!string.IsNullOrWhiteSpace(pkg.SourceUrl))
                UiTooltip.ForLast($"{pkg.PackageId} — {pkg.SourceUrl}");
            else
                UiTooltip.ForLast(pkg.PackageId);

            ImGui.TableNextColumn();
            UiText.Label(App.Loc("dutyflow.repo_flow_count", pkg.Flows.Count)); // {0} 个流程
            if (pkg.ContainsScripts)
            {
                UiLayout.SameLine();
                StatusBadge.Warning(App.Loc("dutyflow.repo_badge_scripts")); // 含脚本
            }
            if (OverridesOfficialFlow(pkg))
            {
                UiLayout.SameLine();
                StatusBadge.Info(App.Loc("dutyflow.repo_badge_overrides")); // 覆盖官方
                UiTooltip.ForLast(App.Loc("dutyflow.repo_overrides_official_hint")); // 包含与官方同副本的流程，启用时优先于官方包（低于本地录制）。
            }

            ImGui.TableNextColumn();
            UiText.Label(string.IsNullOrWhiteSpace(pkg.Version)
                ? App.Loc("dutyflow.repo_local_unknown") // 本地未知版本
                : pkg.Version);

            ImGui.TableNextColumn();
            if (IslandSwitch.Draw($"##df-inst-enable-{pkg.PackageId}", pkg.DisplayName, pkg.Enabled, accent, enabled: !busy))
                repoService.SetPackageEnabled(pkg.PackageId, !pkg.Enabled);

            ImGui.TableNextColumn();
            using (UiLayout.Disabled(busy))
            {
                if (RepositoryUiPrimitives.DrawDangerAction(
                        _repoUninstallPkgDangerStates,
                        $"inst:{pkg.PackageId}",
                        App.Loc("dutyflow.repo_uninstall"), // 卸载
                        App.Loc("dutyflow.repo_uninstall_confirm"), // 确认卸载
                        clock.ElapsedMs))
                {
                    repoService.UninstallPackage(pkg.PackageId);
                }
            }
        }
    }

    private void DrawRepoSourcesCardContent()
    {
        var repoService = repositoryService!;
        var snapshot = repoService.Snapshot;

        RepositoryUiPrimitives.DrawSectionHeader(App.Loc("dutyflow.repo_sources_card")); // 仓库源列表

        if (snapshot.Sources.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("dutyflow.repo_empty")); // 尚未配置第三方仓库，请在上方填写 GitHub、Gitee 或清单地址
            return;
        }

        var query = _repoPackageSearch.Trim();
        var shownSources = 0;
        for (var i = 0; i < snapshot.Sources.Count; i++)
        {
            if (DrawRepoSourceSection(snapshot.Sources[i], snapshot, query))
                shownSources++;
        }

        if (query.Length > 0 && shownSources == 0)
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("dutyflow.repo_no_matches")); // 没有匹配搜索条件的配置包
    }

    private bool DrawRepoSourceSection(DutyFlowSourceSnapshot source, DutyFlowRepositorySnapshot snapshot, string query)
    {
        var displayTitle = RepositoryDisplayNameResolver.Resolve(source.Label, source.Manifest?.Name, source.Url);
        var sourceMatches = query.Length == 0
            || displayTitle.Contains(query, StringComparison.OrdinalIgnoreCase)
            || source.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
            || source.Manifest?.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
            || source.Url.Contains(query, StringComparison.OrdinalIgnoreCase);
        IReadOnlyList<DutyFlowRepositoryPackage>? packagesToDraw = null;
        if (source.Manifest is { Packages: { } allPackages })
        {
            if (!sourceMatches)
            {
                _filteredRepoPackages.Clear();
                for (var i = 0; i < allPackages.Count; i++)
                {
                    if (RemotePackageMatchesQuery(allPackages[i], query))
                        _filteredRepoPackages.Add(allPackages[i]);
                }

                if (_filteredRepoPackages.Count == 0)
                    return false;
                packagesToDraw = _filteredRepoPackages;
            }
            else
            {
                packagesToDraw = allPackages;
            }
        }
        else if (!sourceMatches)
        {
            return false;
        }

        var repoService = repositoryService!;
        var accent = UiColors.Accent();

        using var scope = ImRaii.PushId(source.Url);
        UiLayout.TreeNode($"{displayTitle}##df-source-node", () =>
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(source.Url);
            UiLayout.SameLine();
            DrawRepoSourceStatusBadge(source);
            DrawRepoSourceAuthBadge(source.Auth);

            UiLayout.Spacer();
            if (IslandButton.Draw("##df-src-refresh", App.Loc("dutyflow.repo_refresh"), IslandButtonKind.Bordered, accent, enabled: source.State != DutyFlowSourceProbeState.Probing)) // 刷新
            {
                repoService.ProbeSource(source.Url);
            }

            if (source.Auth is { } auth)
            {
                if (auth.State == DutyFlowSourceAuthState.Authorizing)
                {
                    UiLayout.SameLine();
                    if (IslandButton.Draw("##df-src-auth-cancel", App.Loc("dutyflow.repo_auth_cancel"), IslandButtonKind.Bordered, accent)) // 取消授权
                        repoService.CancelAuthorization(source.Url);
                }
                else if (auth.Descriptor is not null && auth.State is DutyFlowSourceAuthState.Required or DutyFlowSourceAuthState.Failed)
                {
                    UiLayout.SameLine();
                    var authLabel = string.IsNullOrWhiteSpace(auth.Provider)
                        ? App.Loc("dutyflow.repo_auth_login") // 授权登录
                        : App.Loc("dutyflow.repo_auth_login_provider", auth.Provider); // 使用 {0} 授权
                    if (IslandButton.Draw("##df-src-auth-login", authLabel, IslandButtonKind.Primary, accent))
                        repoService.AuthorizeSource(source.Url);
                }
                else if (auth.State == DutyFlowSourceAuthState.Authorized)
                {
                    UiLayout.SameLine();
                    if (IslandButton.Draw("##df-src-auth-signout", App.Loc("dutyflow.repo_auth_signout"), IslandButtonKind.Bordered, accent)) // 退出授权
                        repoService.SignOutSource(source.Url);
                }
            }

            UiLayout.SameLine();
            if (RepositoryUiPrimitives.DrawDangerAction(
                    _repoRemoveSourceDangerStates,
                    source.Url,
                    App.Loc("dutyflow.repo_remove"), // 移除
                    App.Loc("dutyflow.repo_remove_confirm"), // 确认移除
                    clock.ElapsedMs))
            {
                repoService.RemoveSource(source.Url);
            }

            if (source.Auth is { State: DutyFlowSourceAuthState.Authorizing })
            {
                UiLayout.Spacer();
                UiBanner.Info(App.Loc("dutyflow.repo_auth_waiting_hint")); // 已在浏览器打开授权页面，完成确认后将自动刷新仓库。
            }
            else if (source.Auth is { State: DutyFlowSourceAuthState.Failed, Error: { Length: > 0 } authErr })
            {
                UiLayout.Spacer();
                UiBanner.Error(authErr);
            }
            else if (source.State == DutyFlowSourceProbeState.Failed && !string.IsNullOrWhiteSpace(source.Error))
            {
                UiLayout.Spacer();
                UiBanner.Error(source.Error);
            }

            if (source.Manifest is not { } manifest)
                return;

            if (!string.IsNullOrWhiteSpace(manifest.Name) || !string.IsNullOrWhiteSpace(manifest.Author))
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Label($"{manifest.Name ?? displayTitle} ({manifest.Author ?? "-"})");
            }

            if (packagesToDraw is null || packagesToDraw.Count == 0)
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("dutyflow.repo_no_packages")); // 该仓库清单中没有可用的配置包。
                return;
            }

            DrawRepoPackagesTable(source.Url, packagesToDraw, snapshot);
        }, ImGuiTreeNodeFlags.DefaultOpen);
        return true;
    }

    private void DrawRepoPackagesTable(
        string sourceUrl,
        IReadOnlyList<DutyFlowRepositoryPackage> packages,
        DutyFlowRepositorySnapshot snapshot)
    {
        var repoService = repositoryService!;
        var accent = UiColors.Accent();

        using var table = ImRaii.Table("##DfRepoPackagesTable", 5, RepositoryUiPrimitives.PackageTableFlags);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_package")); // 配置包
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_duties")); // 副本与资料片
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_version")); // 版本
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_status")); // 状态
        ImGui.TableSetupColumn(App.Loc("dutyflow.repo_col_actions")); // 操作
        ImGui.TableHeadersRow();

        for (var i = 0; i < packages.Count; i++)
        {
            var pkg = packages[i];
            using var rowScope = ImRaii.PushId(pkg.PackageId);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            UiText.Label(pkg.DisplayName ?? pkg.PackageId);
            if (!string.IsNullOrWhiteSpace(pkg.Description))
                UiTooltip.ForLast(pkg.Description);

            ImGui.TableNextColumn();
            var dutySummary = FormatRemotePackageDuties(pkg);
            UiText.Label(dutySummary);
            if (pkg.Duties.Count > 3)
                UiTooltip.ForLast(string.Join(", ", pkg.Duties));

            ImGui.TableNextColumn();
            var remoteVersion = string.IsNullOrWhiteSpace(pkg.Version) ? "-" : pkg.Version;
            var installed = snapshot.InstalledByPackageId.TryGetValue(pkg.PackageId, out var inst) ? inst : null;
            if (installed is not null)
            {
                var localVersion = string.IsNullOrWhiteSpace(installed.Version)
                    ? App.Loc("dutyflow.repo_local_unknown") // 本地未知版本
                    : installed.Version;
                UiText.Label($"{remoteVersion} ({localVersion})");
            }
            else
            {
                UiText.Label(remoteVersion);
            }

            ImGui.TableNextColumn();
            var compatible = DutyFlowRepositoryManifest.IsFlowSchemaCompatible(pkg);
            var op = snapshot.OperationsByPackageId.TryGetValue(pkg.PackageId, out var opStatus) ? opStatus : null;
            var hasScript = pkg.ContainsScripts || (installed?.ContainsScripts ?? false);
            var overridesOfficial = installed is not null ? OverridesOfficialFlow(installed) : OverridesOfficialDutyList(pkg.Duties);
            var canManage = RepositorySourceArbiter.CanManageTrust(installed, sourceUrl);
            if (canManage)
                DrawRepoPackageStatusCell(compatible, installed, pkg.Version, op, hasScript, overridesOfficial);
            else
                UiText.Disabled(App.Loc("content_packs.installed_elsewhere"));

            ImGui.TableNextColumn();
            var busy = IsPackageOperationBusy(op);
            var actionLabel = installed is null
                ? App.Loc("dutyflow.repo_download") // 下载
                : App.Loc("dutyflow.repo_update"); // 更新
            if (IslandButton.Draw($"##df-dl-{pkg.PackageId}", actionLabel, IslandButtonKind.Primary, accent, enabled: !busy && compatible && canManage))
            {
                repoService.InstallOrUpdatePackage(sourceUrl, pkg.PackageId);
            }

            if (canManage && installed is not null)
            {
                UiLayout.SameLine();
                if (IslandSwitch.Draw($"##df-src-enable-{pkg.PackageId}", installed.DisplayName, installed.Enabled, accent, enabled: !busy))
                    repoService.SetPackageEnabled(pkg.PackageId, !installed.Enabled);

                UiLayout.SameLine();
                using (UiLayout.Disabled(busy))
                {
                    if (RepositoryUiPrimitives.DrawDangerAction(
                            _repoUninstallPkgDangerStates,
                            $"src:{sourceUrl}:{pkg.PackageId}",
                            App.Loc("dutyflow.repo_uninstall"), // 卸载
                            App.Loc("dutyflow.repo_uninstall_confirm"), // 确认卸载
                            clock.ElapsedMs))
                    {
                        repoService.UninstallPackage(pkg.PackageId);
                    }
                }
            }
        }
    }

    private static void DrawRepoSourceStatusBadge(DutyFlowSourceSnapshot source)
    {
        var visualState = source.State switch
        {
            DutyFlowSourceProbeState.Probing => RepositoryProbeVisualState.Probing,
            DutyFlowSourceProbeState.Ready => RepositoryProbeVisualState.Ready,
            DutyFlowSourceProbeState.Failed => RepositoryProbeVisualState.Failed,
            _ => RepositoryProbeVisualState.Idle,
        };
        RepositoryUiPrimitives.DrawProbeStatusBadge(
            visualState,
            App.Loc("dutyflow.repo_status_idle"), // 未探查
            App.Loc("dutyflow.repo_status_probing"), // 探查中…
            App.Loc("dutyflow.repo_status_ready", source.Manifest?.Packages.Count ?? 0), // 就绪（{0} 个包）
            App.Loc("dutyflow.repo_status_failed")); // 探查失败
    }

    private static void DrawRepoSourceAuthBadge(DutyFlowSourceAuthSnapshot? auth)
    {
        if (auth is null || auth.State == DutyFlowSourceAuthState.None)
            return;

        UiLayout.SameLine();
        switch (auth.State)
        {
            case DutyFlowSourceAuthState.Required:
                StatusBadge.Warning(App.Loc("dutyflow.repo_auth_required")); // 需要授权
                break;
            case DutyFlowSourceAuthState.Authorizing:
                StatusBadge.Info(App.Loc("dutyflow.repo_auth_authorizing")); // 等待授权…
                break;
            case DutyFlowSourceAuthState.Authorized:
                var label = string.IsNullOrWhiteSpace(auth.AccountLabel)
                    ? App.Loc("dutyflow.repo_auth_authorized") // 已授权
                    : App.Loc("dutyflow.repo_auth_authorized_as", auth.AccountLabel); // 已授权：{0}
                StatusBadge.Success(label);
                break;
            case DutyFlowSourceAuthState.Failed:
                StatusBadge.Error(App.Loc("dutyflow.repo_auth_failed")); // 授权失败
                break;
        }
    }

    private static void DrawRepoPackageStatusCell(
        bool compatible,
        DutyFlowInstalledPackageInfo? installed,
        string? remoteVersion,
        DutyFlowPackageOperationStatus? op,
        bool hasScript,
        bool overridesOfficial)
    {
        if (op is { State: DutyFlowPackageOperationState.Downloading })
        {
            StatusBadge.Info(App.Loc("dutyflow.repo_op_downloading_status")); // 下载中…
            return;
        }

        if (op is { State: DutyFlowPackageOperationState.Validating })
        {
            StatusBadge.Info(App.Loc("dutyflow.repo_op_validating_status")); // 校验中…
            return;
        }

        if (op is { State: DutyFlowPackageOperationState.Installing })
        {
            StatusBadge.Info(App.Loc("dutyflow.repo_op_installing_status")); // 安装中…
            return;
        }

        if (op is { State: DutyFlowPackageOperationState.Uninstalling })
        {
            StatusBadge.Info(App.Loc("dutyflow.repo_op_uninstalling_status")); // 卸载中…
            return;
        }

        if (op is { State: DutyFlowPackageOperationState.Failed })
        {
            StatusBadge.Error(App.Loc("dutyflow.repo_op_failed")); // 失败
            if (!string.IsNullOrWhiteSpace(op.Error))
                UiTooltip.ForLast(op.Error);
            return;
        }

        if (!compatible)
        {
            StatusBadge.Error(App.Loc("dutyflow.repo_incompatible_status")); // 架构不兼容
            return;
        }

        if (installed is null)
        {
            UiText.Disabled(App.Loc("dutyflow.repo_not_installed_status")); // 未安装
        }
        else if (!installed.Enabled)
        {
            StatusBadge.Warning(App.Loc("dutyflow.repo_pkg_disabled")); // 已停用
        }
        else if (!string.IsNullOrWhiteSpace(remoteVersion)
                 && !string.IsNullOrWhiteSpace(installed.Version)
                 && DutyFlowRepositoryManifest.IsNewerVersion(remoteVersion, installed.Version))
        {
            StatusBadge.Warning(App.Loc("dutyflow.repo_update_available")); // 可更新
        }
        else
        {
            StatusBadge.Success(App.Loc("dutyflow.repo_installed_status")); // 已安装
        }

        if (hasScript)
        {
            UiLayout.SameLine();
            StatusBadge.Warning(App.Loc("dutyflow.repo_badge_scripts")); // 含脚本
        }

        if (overridesOfficial)
        {
            UiLayout.SameLine();
            StatusBadge.Info(App.Loc("dutyflow.repo_badge_overrides")); // 覆盖官方
            UiTooltip.ForLast(App.Loc("dutyflow.repo_overrides_official_hint")); // 包含与官方同副本的流程，启用时优先于官方包（低于本地录制）。
        }
    }

    private void EnsureOfficialFlowKeysLoaded()
    {
        if (_officialFlowKeysLoaded)
            return;

        _officialFlowKeysLoaded = true;
        if (!ContentPackLocator.TryCreate(pathLayout?.OfficialPackDirectory, secondaryPath: null, out var resolver)
            || resolver.IsEmpty)
        {
            return;
        }

        var entries = resolver.GetEntriesByRole(ContentPackRoles.Flow);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.TerritoryId is { } tid && tid != 0u)
                _officialFlowTerritories.Add(tid);
            if (!string.IsNullOrWhiteSpace(entry.DutyKey))
                _officialFlowDutyKeys.Add(entry.DutyKey);
        }
    }

    private bool OverridesOfficialFlow(DutyFlowInstalledPackageInfo pkg)
    {
        for (var i = 0; i < pkg.Flows.Count; i++)
        {
            var flow = pkg.Flows[i];
            if ((flow.TerritoryId != 0u && _officialFlowTerritories.Contains(flow.TerritoryId))
                || (!string.IsNullOrWhiteSpace(flow.DutyKey) && _officialFlowDutyKeys.Contains(flow.DutyKey)))
            {
                return true;
            }
        }

        return false;
    }

    private bool OverridesOfficialDutyList(IReadOnlyList<string> duties)
    {
        for (var i = 0; i < duties.Count; i++)
        {
            if (_officialFlowDutyKeys.Contains(duties[i]))
                return true;
        }

        return false;
    }

    private static bool IsPackageOperationBusy(DutyFlowPackageOperationStatus? op) =>
        op is { State: DutyFlowPackageOperationState.Downloading or DutyFlowPackageOperationState.Validating or DutyFlowPackageOperationState.Installing or DutyFlowPackageOperationState.Uninstalling };

    private static bool RemotePackageMatchesQuery(DutyFlowRepositoryPackage pkg, string query)
    {
        if (pkg.PackageId.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.DisplayName is not null && pkg.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.Description is not null && pkg.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.Expansion is not null && pkg.Expansion.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        for (var i = 0; i < pkg.Duties.Count; i++)
        {
            if (pkg.Duties[i].Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool InstalledPackageMatchesQuery(DutyFlowInstalledPackageInfo pkg, string query)
    {
        if (pkg.PackageId.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        for (var i = 0; i < pkg.Flows.Count; i++)
        {
            var flow = pkg.Flows[i];
            if (flow.DutyKey.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (flow.DisplayName is not null && flow.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }

    private static string FormatRemotePackageDuties(DutyFlowRepositoryPackage pkg)
    {
        var exp = string.IsNullOrWhiteSpace(pkg.Expansion) ? string.Empty : $"[{pkg.Expansion.Trim()}] ";
        if (pkg.Duties.Count == 0)
            return exp.Length > 0 ? exp.TrimEnd() : "-";
        if (pkg.Duties.Count <= 3)
            return exp + string.Join(", ", pkg.Duties);
        return $"{exp}{pkg.Duties[0]}, {pkg.Duties[1]} (+{pkg.Duties.Count - 2})";
    }
}
