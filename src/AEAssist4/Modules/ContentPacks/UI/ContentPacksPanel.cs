using System.Globalization;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ContentPacks.UI;

/// <summary>
/// 配置仓库管理面板（采用与副本流程统一的四卡浮岛配置仓库范式，严格走 <c>AEAssist4.ImGuiEx</c>）：
/// 包含工具栏卡、添加配置仓库/本地导入卡、已安装配置包表格（含按角色授权展开面板）、仓库源列表与可折叠本地稿/冲突面板。
/// </summary>
[Service]
internal sealed class ContentPacksPanel : IDisposable
{
    public const int SubTabInstalled = 0;
    public const int SubTabDrafts = 1;
    public const int SubTabConflicts = 2;

    private readonly ContentPacksViewModel _vm;
    private readonly IClock _clock;
    private readonly TrustRepositoryPanel? _trustPanel;
    private readonly Card _toolbarCard;
    private readonly Card _addCard;
    private readonly Card _installedCard;
    private readonly Card _sourcesCard;
    private readonly Action _drawDraftsBody;
    private readonly Action _drawConflictsBody;
    private readonly Dictionary<string, UiDangerButtonState> _uninstallConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _removeSourceConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _rebaseConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _deleteDraftConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _selectedRolesScratch = new(8);
    private readonly List<ContentPackRemoteEntry> _filteredRemotePacks = [];

    private string? _openDirError;
    private bool _draftsExpanded;
    private bool _conflictsExpanded;
    private bool _userToggledDrafts;
    private bool _userToggledConflicts;
    private int _activeSubTab;
    private bool _disposed;

    /// <summary>构造配置仓库管理面板。</summary>
    public ContentPacksPanel(
        IContentPackRuntime runtime,
        IClock clock,
        IContentPackInstallService? installService = null,
        ICharacterIdentityProvider? characterIdentity = null,
        RuntimePathLayout? pathLayout = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        if (installService is ContentPackInstallService { Trust: { } adapter })
            _trustPanel = new TrustRepositoryPanel(adapter.Service, clock, pathLayout, installService);
        _vm = new ContentPacksViewModel(runtime, installService, characterIdentity, static key => App.Loc(key));

        _toolbarCard = new Card { Id = "cp_toolbar_card", ContentsAction = DrawToolbarCardContent };
        _addCard = new Card { Id = "cp_add_card", ContentsAction = DrawAddCardContent };
        _installedCard = new Card { Id = "cp_installed_card", ContentsAction = DrawInstalledCardContent };
        _sourcesCard = new Card { Id = "cp_sources_card", ContentsAction = DrawSourcesCardContent };
        _drawDraftsBody = DrawDraftsBody;
        _drawConflictsBody = DrawConflictsBody;
    }

    /// <summary>当前激活分区索引（兼容旧接口：0 = 已安装包，1 = 本地稿，2 = 冲突与来源）。</summary>
    public int ActiveSubTab => _activeSubTab;

    /// <summary>切换到指定分区并展开对应面板。</summary>
    public void SelectSubTab(int tab)
    {
        _activeSubTab = Math.Clamp(tab, SubTabInstalled, SubTabConflicts);
        if (_activeSubTab == SubTabDrafts)
        {
            _draftsExpanded = true;
            _userToggledDrafts = true;
        }
        else if (_activeSubTab == SubTabConflicts)
        {
            _conflictsExpanded = true;
            _userToggledConflicts = true;
        }
    }

    /// <summary>绘制配置仓库管理页面主体。</summary>
    public void DrawContent()
    {
        _vm.EnsureInitialRepositoryProbe();

        DrawContextualBanners();

        _toolbarCard.Draw();
        _addCard.Draw();
        _installedCard.Draw();
        _sourcesCard.Draw();
        DrawAdvancedCollapsibleSections();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _vm.Dispose();
    }

    private void DrawContextualBanners()
    {
        var accent = UiColors.Accent();
        var hasBanner = false;

        if (_vm.HasTempReplayOverride)
        {
            UiBanner.Warning(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.banner_replay_override"), // 当前会话存在 {0} 项临时回放覆写
                _vm.TempReplayOverrideCount));
            if (IslandButton.Draw("##cp-clear-replay", App.Loc("content_packs.clear_replay"), IslandButtonKind.Bordered, accent)) // 清除临时覆写
                _vm.ClearTemporaryReplayOverrides();
            hasBanner = true;
        }

        if (_vm.IsLoggedOut)
        {
            if (hasBanner)
                UiLayout.Spacer();
            UiBanner.Info(App.Loc("content_packs.banner_logged_out")); // 当前未登录角色，授权开关已禁用（仅官方包生效）
            hasBanner = true;
        }

        if (_vm.HasLegacyLocalFolders)
        {
            if (hasBanner)
                UiLayout.Spacer();
            UiBanner.Warning(App.Loc("content_packs.banner_legacy_local")); // 检测到旧版 local 目录，不会自动加载
            hasBanner = true;
        }

        var job = _vm.JobStatus;
        if (job.State == ContentPackInstallJobState.Running)
        {
            if (hasBanner)
                UiLayout.Spacer();
            var pct = (int)Math.Clamp(job.Progress * 100f, 0f, 100f);
            UiBanner.Info(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_running"), // 后台任务执行中：{0}（{1}%）
                job.Target ?? job.Operation,
                pct));
            hasBanner = true;
        }
        else if (job.State == ContentPackInstallJobState.Failed && !string.IsNullOrWhiteSpace(job.Message))
        {
            if (hasBanner)
                UiLayout.Spacer();
            UiBanner.Error(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_failed"), // 操作失败：{0}
                job.Message));
            hasBanner = true;
        }
        else if (job.State == ContentPackInstallJobState.Succeeded && !string.IsNullOrWhiteSpace(job.Target))
        {
            if (hasBanner)
                UiLayout.Spacer();
            UiBanner.Info(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_succeeded"), // 操作完成：{0}
                job.Target));
            hasBanner = true;
        }

        if (!string.IsNullOrWhiteSpace(_vm.FeedbackMessage))
        {
            if (hasBanner)
                UiLayout.Spacer();
            if (_vm.FeedbackIsError)
                UiBanner.Error(_vm.FeedbackMessage);
            else
                UiBanner.Info(_vm.FeedbackMessage);
            hasBanner = true;
        }

        if (hasBanner)
            UiLayout.Spacer();
    }

    private void DrawToolbarCardContent()
    {
        var accent = UiColors.Accent();

        RepositoryUiPrimitives.DrawSectionHeader(App.Loc("system.tab_content_packs")); // 配置仓库
        RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.root_dir", _vm.PacksRoot)); // 仓库目录：{0}

        UiLayout.Spacer();
        if (IslandButton.Draw("##cp-refresh", App.Loc("content_packs.refresh"), IslandButtonKind.Bordered, accent)) // 刷新
        {
            _vm.Refresh();
            _vm.ProbeAllRepositorySources();
        }

        UiLayout.SameLine();
        if (IslandButton.Draw("##cp-check-updates", App.Loc("content_packs.check_updates"), IslandButtonKind.Bordered, accent)) // 检查更新
        {
            _ = _vm.CheckForUpdatesAsync();
        }

        UiLayout.SameLine();
        if (IslandButton.Draw("##cp-open-packs", App.Loc("content_packs.open_packs_dir"), IslandButtonKind.Bordered, accent)) // 打开仓库目录
            RepositoryUiPrimitives.TryOpenDirectory(_vm.PacksRoot, out _openDirError);

        if (!string.IsNullOrWhiteSpace(_openDirError))
        {
            UiLayout.Spacer();
            UiBanner.Error(_openDirError);
        }

        UiLayout.Spacer();
        var query = _vm.SearchQuery;
        if (RepositoryUiPrimitives.DrawSearchBox("##cp-search", App.Loc("content_packs.search_hint"), ref query)) // 搜索配置包、仓库源、副本或草稿…
            _vm.SearchQuery = query;
    }

    private void DrawAddCardContent()
    {
        var accent = UiColors.Accent();

        RepositoryUiPrimitives.DrawSectionHeader(SettingSearch.Label("content_packs.add_repo_title")); // 添加配置仓库或导入本地包

        var remoteUrl = _vm.RemoteUrlInput;
        var urlLabel = App.Loc("content_packs.remote_url_label"); // 仓库或归档地址
        using (UiLayout.WithLabeledItemWidth(360f, urlLabel))
        {
            if (UiInput.Text(urlLabel + "##cp-remote-url", ref remoteUrl, maxLength: 512))
                _vm.RemoteUrlInput = remoteUrl;
        }
        UiTooltip.ForLast(App.Loc("content_packs.remote_url_hint")); // 输入 HTTPS 仓库索引地址或 .zip 归档直链。

        var remoteLabel = _vm.RemoteLabelInput;
        var nameLabel = App.Loc("content_packs.repo_name_label"); // 备注名（可选）
        using (UiLayout.WithLabeledItemWidth(240f, nameLabel))
        {
            if (UiInput.Text(nameLabel + "##cp-remote-label", ref remoteLabel, maxLength: 64))
                _vm.RemoteLabelInput = remoteLabel;
        }

        UiLayout.Spacer();
        if (IslandButton.Draw("##cp-add-repo", App.Loc("content_packs.add_and_probe"), IslandButtonKind.Primary, accent)) // 添加并探查
            _vm.AddRepositoryOrInstallArchive();

        UiLayout.Spacer();
        UiLayout.Divider();

        var localPath = _vm.LocalPathInput;
        var localLabel = App.Loc("content_packs.local_path_label"); // 本地包路径
        using (UiLayout.WithLabeledItemWidth(320f, localLabel))
        {
            if (UiInput.Text(localLabel + "##cp-local-path", ref localPath, maxLength: 512))
                _vm.LocalPathInput = localPath;
        }
        UiTooltip.ForLast(App.Loc("content_packs.local_path_hint")); // 输入 .zip 归档或含 pack.json 的本地目录路径。
        UiLayout.SameLine();
        if (IslandButton.Draw("##cp-import-local", App.Loc("content_packs.import_local"), IslandButtonKind.Bordered, accent)) // 导入本地包
            _ = _vm.ImportLocalAsync();
    }

    private void DrawInstalledCardContent()
    {
        DrawInstalledPacks();
        _trustPanel?.DrawInstalled(_vm.SearchQuery.Trim());
    }

    private void DrawInstalledPacks()
    {
        var packs = _vm.InstalledPacks;
        var accent = UiColors.Accent();

        UiText.Label(SettingSearch.Label("content_packs.installed_card")); // 已安装的配置包
        UiLayout.SameLine();
        StatusBadge.Info(App.Loc("content_packs.count_badge", packs.Count)); // {0} 个
        if (!_vm.IsLoggedOut)
        {
            UiLayout.SameLine();
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            {
                var cidText = ContentPackLifecycleService.FormatCharacterKey(_vm.CurrentContentId);
                UiText.Label(string.Format(
                    CultureInfo.InvariantCulture,
                    App.Loc("content_packs.banner_character"), // 当前授权角色：{0}（仅对该角色生效）
                    cidText));
            }
        }

        UiLayout.Divider();

        if (packs.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(string.IsNullOrWhiteSpace(_vm.SearchQuery)
                ? App.Loc("content_packs.no_managed_packs") // 尚未安装第三方配置包，请在上方添加仓库或导入本地包
                : App.Loc("content_packs.sources_no_matches")); // 没有匹配搜索条件的配置包
            return;
        }

        var hasManaged = false;
        using (var table = ImRaii.Table("##CpInstalledTable", 5, RepositoryUiPrimitives.PackageTableFlags))
        {
            if (table)
            {
                ImGui.TableSetupColumn(App.Loc("content_packs.col_package")); // 配置包
                ImGui.TableSetupColumn(App.Loc("content_packs.col_contents")); // 内容
                ImGui.TableSetupColumn(App.Loc("content_packs.col_version")); // 版本
                ImGui.TableSetupColumn(App.Loc("content_packs.col_auth")); // 授权
                ImGui.TableSetupColumn(App.Loc("content_packs.col_actions")); // 操作
                ImGui.TableHeadersRow();

                for (var i = 0; i < packs.Count; i++)
                {
                    var pack = packs[i];
                    if (!pack.IsOfficial)
                        hasManaged = true;
                    DrawInstalledPackRow(pack, accent);
                }
            }
        }

        if (!hasManaged && string.IsNullOrWhiteSpace(_vm.SearchQuery))
        {
            UiLayout.Spacer();
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.no_managed_packs")); // 尚未安装第三方配置包，请在上方添加仓库或导入本地包
        }

        if (_vm.SelectedAuthPackId is { } selectedId
            && _vm.FindVisiblePack(selectedId) is { IsOfficial: false } selectedPack)
        {
            UiLayout.Spacer();
            UiLayout.Divider();
            DrawManagedPackAuthDrawer(selectedPack, accent);
        }
    }

    private void DrawInstalledPackRow(ContentPackCardModel pack, System.Numerics.Vector4 accent)
    {
        using var rowScope = ImRaii.PushId($"cp_inst_{pack.PackId}");
        ImGui.TableNextRow();

        // 列 0：配置包 + 来源徽章
        ImGui.TableNextColumn();
        UiText.Label(pack.PackId);
        if (pack.IsOfficial)
            UiTooltip.ForLast(App.Loc("content_packs.official_summary")); // 内置只读基线，不可卸载或修改
        else
            UiTooltip.ForLast($"{pack.SourceId} · {pack.ShortSha256}");

        UiLayout.SameLine();
        if (pack.IsOfficial)
            StatusBadge.Info(App.Loc("content_packs.official_badge")); // 官方只读
        else
            StatusBadge.Draw(App.Loc("content_packs.managed_badge"), accent); // 受管包

        // 列 1：内容与完整性/脚本徽章
        ImGui.TableNextColumn();
        UiText.Label(App.Loc("content_packs.entry_count", pack.EntryCount)); // {0} 条
        UiLayout.SameLine();
        if (pack.IntegrityValid)
            StatusBadge.Success(App.Loc("content_packs.integrity_ok")); // 校验通过
        else
        {
            StatusBadge.Error(App.Loc("content_packs.integrity_invalid")); // 校验失败
            if (!string.IsNullOrWhiteSpace(pack.IntegrityError))
                UiTooltip.ForLast(pack.IntegrityError);
        }

        if (pack.ContainsScripts)
        {
            UiLayout.SameLine();
            StatusBadge.Warning(App.Loc("content_packs.script_badge")); // 脚本
        }

        // 列 2：版本与更新提示
        ImGui.TableNextColumn();
        UiText.Label(pack.Version);
        UiTooltip.ForLast($"{App.Loc("content_packs.meta_hash")}: {pack.ShortSha256}"); // 哈希
        if (pack.HasUpdate && !string.IsNullOrWhiteSpace(pack.AvailableVersion))
        {
            UiLayout.SameLine();
            StatusBadge.Warning(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.update_available"), // 可更新至 {0}
                pack.AvailableVersion));
        }

        // 列 3：授权状态与展开按钮
        ImGui.TableNextColumn();
        if (pack.IsOfficial)
        {
            UiText.Disabled(App.Loc("content_packs.official_badge")); // 官方只读
        }
        else
        {
            var isSelected = string.Equals(_vm.SelectedAuthPackId, pack.PackId, StringComparison.OrdinalIgnoreCase);
            var authBtnLabel = isSelected
                ? App.Loc("content_packs.auth_close") // 收起授权
                : App.Loc("content_packs.auth_manage"); // 管理授权
            if (IslandButton.Draw("##cp-auth-toggle", authBtnLabel, isSelected ? IslandButtonKind.Primary : IslandButtonKind.Bordered, accent))
                _vm.SelectedAuthPackId = isSelected ? null : pack.PackId;

            if (pack.RoleGroups.Count > 0)
            {
                UiLayout.SameLine();
                using (UiColors.Push(ImGuiCol.Text, pack.AuthorizedRoleCount > 0 ? UiColors.Success : UiColors.TextMuted()))
                    UiText.Label(App.Loc("content_packs.auth_summary", pack.AuthorizedRoleCount, pack.RoleGroups.Count)); // {0}/{1} 项已授权
            }
        }

        // 列 4：操作
        ImGui.TableNextColumn();
        if (pack.IsOfficial)
        {
            UiText.Disabled("-");
            return;
        }

        if (pack.HasUpdate)
        {
            if (IslandButton.Draw("##cp-update", App.Loc("content_packs.update_pack"), IslandButtonKind.Primary, accent)) // 更新
                _ = _vm.UpdatePackAsync(pack.PackId);
            UiLayout.SameLine();
        }

        if (IslandButton.Draw("##cp-reval", App.Loc("content_packs.revalidate"), IslandButtonKind.Bordered, accent)) // 重校验
            _vm.Refresh();

        UiLayout.SameLine();
        if (RepositoryUiPrimitives.DrawDangerAction(
                _uninstallConfirmStates,
                pack.PackId,
                App.Loc("content_packs.uninstall"), // 卸载
                App.Loc("content_packs.uninstall_confirm"), // 确认卸载
                _clock.ElapsedMs))
        {
            _vm.UninstallPack(pack.PackId);
        }
        UiTooltip.ForLast(App.Loc("content_packs.uninstall_hint")); // 卸载会删除该受管包及全部角色授权，但保留本地稿文件。
    }

    private void DrawManagedPackAuthDrawer(ContentPackCardModel pack, System.Numerics.Vector4 accent)
    {
        UiText.Label(App.Loc("content_packs.auth_panel_title", pack.PackId)); // 角色授权：{0}
        UiLayout.SameLine();
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label($"{pack.SourceId} · {pack.Version} · {pack.ShortSha256}");

        if (!string.IsNullOrWhiteSpace(pack.IntegrityError))
        {
            UiLayout.Spacer();
            UiBanner.Error(pack.IntegrityError);
        }

        if (pack.ContainsScripts)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("content_packs.script_warning")); // 含可执行 C# 脚本，仅在信任该来源时授权
        }

        UiLayout.Spacer();
        if (pack.RoleGroups.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.no_role_entries")); // 该包不含可授权条目
        }
        else
        {
            using (UiLayout.Disabled(!_vm.CanAuthorize))
            {
                for (var i = 0; i < pack.RoleGroups.Count; i++)
                {
                    var group = pack.RoleGroups[i];
                    var checkedVal = group.PendingAuthorized;
                    if (ConfigCheckbox.Draw($"{group.Role} ({group.EntryCount})##cp-auth-{pack.PackId}-{group.Role}", ref checkedVal))
                        group.PendingAuthorized = checkedVal;
                    if (string.Equals(group.Role, ContentPackAuthorizationScopes.JobAxisScripts, StringComparison.Ordinal))
                        UiTooltip.ForLast(App.Loc("content_packs.job_axis_scripts_hint")); // 允许编译 jobAxis.files[] 中折叠的阶段 C# 脚本；与 jobAxis JSON 数据授权相互独立，仅在信任该来源时开启。
                    if (group.IsScriptRole)
                    {
                        UiLayout.SameLine();
                        StatusBadge.Warning(App.Loc("content_packs.script_badge")); // 脚本
                    }
                }
            }
        }

        UiLayout.Spacer();
        using (UiLayout.Disabled(!_vm.CanAuthorize))
        {
            if (IslandButton.Draw("##cp-apply-auth", App.Loc("content_packs.apply_auth"), IslandButtonKind.Primary, accent, enabled: _vm.CanAuthorize)) // 应用授权
            {
                _selectedRolesScratch.Clear();
                for (var i = 0; i < pack.RoleGroups.Count; i++)
                {
                    if (pack.RoleGroups[i].PendingAuthorized)
                        _selectedRolesScratch.Add(pack.RoleGroups[i].Role);
                }
                _vm.ApplyPackAuthorizations(pack.PackId, _selectedRolesScratch);
            }

            UiLayout.SameLine();
            if (IslandButton.Draw("##cp-revoke-auth", App.Loc("content_packs.revoke_all"), IslandButtonKind.Bordered, accent, enabled: _vm.CanAuthorize)) // 撤销全部
                _vm.RevokeAllPackAuthorizations(pack.PackId);
        }
    }

    private void DrawSourcesCardContent()
    {
        var sources = _vm.RepositorySources;

        RepositoryUiPrimitives.DrawSectionHeader(SettingSearch.Label("content_packs.sources_card")); // 仓库源列表

        if (sources.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.sources_empty")); // 尚未配置第三方仓库源，请在上方输入仓库索引地址
            return;
        }

        var query = _vm.SearchQuery.Trim();
        var shownSources = 0;
        for (var i = 0; i < sources.Count; i++)
        {
            if (DrawRepositorySourceSection(sources[i], query))
                shownSources++;
        }

        if (query.Length > 0 && shownSources == 0)
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.sources_no_matches")); // 没有匹配搜索条件的配置包
    }

    private bool DrawRepositorySourceSection(ContentPackRepositorySourceSnapshot source, string query)
    {
        if (source.IsTrustRepository)
            return _trustPanel?.DrawSource(source.Url, query) ?? false;

        var displayTitle = RepositoryDisplayNameResolver.Resolve(source.Label, source.Index?.DisplayName, source.Url);
        IReadOnlyList<ContentPackRemoteEntry>? packsToDraw = null;
        if (source.Index is { Packs: { } allPacks })
        {
            if (query.Length > 0)
            {
                _filteredRemotePacks.Clear();
                for (var i = 0; i < allPacks.Count; i++)
                {
                    if (RemotePackMatchesQuery(allPacks[i], source, query))
                        _filteredRemotePacks.Add(allPacks[i]);
                }

                if (_filteredRemotePacks.Count == 0)
                    return false;
                packsToDraw = _filteredRemotePacks;
            }
            else
            {
                packsToDraw = allPacks;
            }
        }
        else if (query.Length > 0)
        {
            if (!displayTitle.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !source.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !source.Url.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        var accent = UiColors.Accent();
        using var scope = ImRaii.PushId(source.Url);
        UiLayout.TreeNode($"{displayTitle}##cp-source-node", () =>
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(source.Url);
            UiLayout.SameLine();
            RepositoryUiPrimitives.DrawProbeStatusBadge(
                MapProbeVisualState(source.State),
                App.Loc("content_packs.source_status_idle"), // 未探查
                App.Loc("content_packs.source_status_probing"), // 探查中…
                App.Loc("content_packs.source_status_ready", source.Index?.Packs.Count ?? 0), // 就绪（{0} 个包）
                App.Loc("content_packs.source_status_failed")); // 探查失败

            UiLayout.Spacer();
            if (IslandButton.Draw("##cp-src-refresh", App.Loc("content_packs.refresh"), IslandButtonKind.Bordered, accent, enabled: source.State != ContentPackRepoProbeState.Probing)) // 刷新
                _vm.ProbeRepositorySource(source.Url);

            UiLayout.SameLine();
            if (RepositoryUiPrimitives.DrawDangerAction(
                    _removeSourceConfirmStates,
                    source.Url,
                    App.Loc("content_packs.source_remove"), // 移除
                    App.Loc("content_packs.source_remove_confirm"), // 确认移除
                    _clock.ElapsedMs))
            {
                _vm.RemoveRepositorySource(source.Url);
            }

            if (source.State == ContentPackRepoProbeState.Failed && !string.IsNullOrWhiteSpace(source.Error))
            {
                UiLayout.Spacer();
                UiBanner.Error(source.Error);
            }

            if (source.Index is not { } index)
                return;

            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label($"{index.DisplayName} ({index.SourceId})");

            if (packsToDraw is null || packsToDraw.Count == 0)
            {
                RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.source_no_packages")); // 该仓库索引中没有可用的配置包
                return;
            }

            DrawRemotePacksTable(source.Url, index.SourceId, packsToDraw, accent);
        }, ImGuiTreeNodeFlags.DefaultOpen);

        return true;
    }

    private void DrawRemotePacksTable(
        string sourceUrl,
        string sourceId,
        IReadOnlyList<ContentPackRemoteEntry> packs,
        System.Numerics.Vector4 accent)
    {
        var busy = _vm.JobStatus.State == ContentPackInstallJobState.Running;

        using var table = ImRaii.Table("##CpRemotePacksTable", 5, RepositoryUiPrimitives.PackageTableFlags);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("content_packs.col_package")); // 配置包
        ImGui.TableSetupColumn(App.Loc("content_packs.meta_source")); // 来源
        ImGui.TableSetupColumn(App.Loc("content_packs.col_version")); // 版本
        ImGui.TableSetupColumn(App.Loc("content_packs.col_status")); // 状态
        ImGui.TableSetupColumn(App.Loc("content_packs.col_actions")); // 操作
        ImGui.TableHeadersRow();

        for (var i = 0; i < packs.Count; i++)
        {
            var remote = packs[i];
            var installed = _vm.FindInstalledPack(remote.PackId);
            var canInstall = RepositorySourceArbiter.CanInstall(installed?.TrackedSource, sourceUrl, sourceId);
            var hasUpdate = canInstall && installed is not null && !string.Equals(installed.Version, remote.Version, StringComparison.Ordinal);

            using var rowScope = ImRaii.PushId(remote.PackId);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            UiText.Label(remote.PackId);
            if (!string.IsNullOrWhiteSpace(remote.UpdatedAt))
                UiTooltip.ForLast(remote.UpdatedAt);

            ImGui.TableNextColumn();
            UiText.Label(sourceId);

            ImGui.TableNextColumn();
            if (installed is not null)
                UiText.Label($"{remote.Version} ({installed.Version})");
            else
                UiText.Label(remote.Version);

            ImGui.TableNextColumn();
            if (installed is null)
                UiText.Disabled(App.Loc("content_packs.not_installed")); // 未安装
            else if (!canInstall)
                UiText.Disabled(App.Loc("content_packs.installed_elsewhere"));
            else if (hasUpdate)
                StatusBadge.Warning(App.Loc("content_packs.update_available", remote.Version)); // 可更新至 {0}
            else
                StatusBadge.Success(App.Loc("content_packs.installed_status")); // 已安装

            ImGui.TableNextColumn();
            var actionLabel = installed is null
                ? App.Loc("content_packs.download") // 下载
                : App.Loc("content_packs.update_pack"); // 更新
            if (IslandButton.Draw("##cp-dl", actionLabel, IslandButtonKind.Primary, accent, enabled: !busy && canInstall))
                _ = _vm.InstallFromRepositoryAsync(sourceUrl, remote.PackId);

            if (canInstall && installed is { IsOfficial: false })
            {
                UiLayout.SameLine();
                if (IslandButton.Draw("##cp-src-auth", App.Loc("content_packs.auth_manage"), IslandButtonKind.Bordered, accent)) // 管理授权
                    _vm.SelectedAuthPackId = remote.PackId;

                UiLayout.SameLine();
                using (UiLayout.Disabled(busy))
                {
                    if (RepositoryUiPrimitives.DrawDangerAction(
                            _uninstallConfirmStates,
                            $"src:{sourceUrl}:{remote.PackId}",
                            App.Loc("content_packs.uninstall"), // 卸载
                            App.Loc("content_packs.uninstall_confirm"), // 确认卸载
                            _clock.ElapsedMs))
                    {
                        _vm.UninstallPack(remote.PackId);
                    }
                }
            }
        }
    }

    private void DrawAdvancedCollapsibleSections()
    {
        var draftsCount = _vm.Drafts.Count;
        var conflictsCount = _vm.Conflicts.Count;

        if (!_userToggledDrafts)
            _draftsExpanded = draftsCount > 0;
        if (!_userToggledConflicts)
            _conflictsExpanded = conflictsCount > 0;

        var draftsExpanded = _draftsExpanded;
        var draftsSummary = App.Loc("content_packs.advanced_drafts_summary", draftsCount); // {0} 个本地稿
        if (CollapsibleCard.Draw(
                "##cp-drafts-section",
                SettingSearch.Label("content_packs.tab_drafts"), // 本地稿
                IslandGlyph.Route,
                draftsCount > 0 ? UiColors.Accent() : UiColors.TextMuted(),
                ref draftsExpanded,
                _drawDraftsBody,
                draftsSummary))
        {
            _draftsExpanded = draftsExpanded;
            _userToggledDrafts = true;
        }

        var conflictsExpanded = _conflictsExpanded;
        var conflictsSummary = App.Loc("content_packs.advanced_conflicts_summary", conflictsCount, _vm.TotalEffectiveSourceCount); // {0} 项冲突 · {1} 条生效
        if (CollapsibleCard.Draw(
                "##cp-conflicts-section",
                SettingSearch.Label("content_packs.tab_conflicts"), // 冲突与来源
                IslandGlyph.Database,
                conflictsCount > 0 ? UiColors.Warning : UiColors.TextMuted(),
                ref conflictsExpanded,
                _drawConflictsBody,
                conflictsSummary))
        {
            _conflictsExpanded = conflictsExpanded;
            _userToggledConflicts = true;
        }
    }

    private void DrawDraftsBody()
    {
        var drafts = _vm.Drafts;
        if (drafts.Count == 0)
        {
            RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.no_drafts")); // 当前没有本地稿
            return;
        }

        var accent = UiColors.Accent();
        for (var i = 0; i < drafts.Count; i++)
        {
            if (i > 0)
                UiLayout.Divider();
            DrawDraftItem(drafts[i], accent);
        }
    }

    private void DrawDraftItem(ContentPackDraftCardModel draft, System.Numerics.Vector4 accent)
    {
        using var scope = ImRaii.PushId($"cp_draft_{draft.DraftId}");
        UiText.Label(draft.DraftId);
        UiLayout.SameLine();
        switch (draft.Status)
        {
            case ContentPackDraftStatus.Active:
                StatusBadge.Success(App.Loc("content_packs.draft_active")); // 可用
                break;
            case ContentPackDraftStatus.Disabled:
                StatusBadge.Warning(App.Loc("content_packs.draft_disabled")); // 已停用
                break;
            default:
                StatusBadge.Error(App.Loc("content_packs.draft_invalid")); // 无效
                break;
        }

        DrawMetaRow(App.Loc("content_packs.meta_base"), $"{draft.BasePackId} ({draft.BaseVersion})"); // 基包
        UiLayout.SameLine();
        DrawMetaRow(App.Loc("content_packs.meta_hash"), draft.ShortBaseHash); // 哈希
        UiLayout.SameLine();
        DrawMetaRow(App.Loc("content_packs.meta_files"), draft.FileCount.ToString(CultureInfo.InvariantCulture)); // 文件

        if (!string.IsNullOrWhiteSpace(draft.LocalizedReason))
            UiBanner.Warning(draft.LocalizedReason);

        var compatKey = draft.IsCompatibleWithCurrentBase
            ? "content_packs.draft_compat_ok" // 兼容性检查通过（{0}/{1} 个文件匹配当前基包）
            : "content_packs.draft_compat_missing"; // 部分文件已从当前基包移除（{0}/{1} 个匹配）
        using (UiColors.Push(ImGuiCol.Text, draft.IsCompatibleWithCurrentBase ? UiColors.TextMuted() : UiColors.Warning))
        {
            UiText.Wrapped(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc(compatKey),
                draft.CompatibleFileCount,
                draft.FileCount));
        }

        if (draft.ContainsScripts)
            UiBanner.Warning(App.Loc("content_packs.script_warning")); // 含可执行 C# 脚本，仅在信任该来源时授权

        var canAuthDraft = _vm.CanAuthorize && draft.Status == ContentPackDraftStatus.Active;
        if (draft.RoleGroups.Count > 0)
        {
            UiLayout.Spacer();
            using (UiLayout.Disabled(!canAuthDraft))
            {
                for (var i = 0; i < draft.RoleGroups.Count; i++)
                {
                    var group = draft.RoleGroups[i];
                    var checkedVal = group.PendingAuthorized;
                    if (ConfigCheckbox.Draw($"{group.Role} ({group.EntryCount})##cp-draft-auth-{draft.DraftId}-{group.Role}", ref checkedVal))
                        group.PendingAuthorized = checkedVal;
                    if (string.Equals(group.Role, ContentPackAuthorizationScopes.JobAxisScripts, StringComparison.Ordinal))
                        UiTooltip.ForLast(App.Loc("content_packs.job_axis_scripts_hint")); // 允许编译 jobAxis.files[] 中折叠的阶段 C# 脚本；与 jobAxis JSON 数据授权相互独立，仅在信任该来源时开启。
                    if (group.IsScriptRole)
                    {
                        UiLayout.SameLine();
                        StatusBadge.Warning(App.Loc("content_packs.script_badge")); // 脚本
                    }
                }
            }
        }

        UiLayout.Spacer();
        using (UiLayout.Disabled(!canAuthDraft))
        {
            if (IslandButton.Draw("##cp-draft-apply", App.Loc("content_packs.apply_auth"), IslandButtonKind.Primary, accent, enabled: canAuthDraft)) // 应用授权
            {
                _selectedRolesScratch.Clear();
                for (var i = 0; i < draft.RoleGroups.Count; i++)
                {
                    if (draft.RoleGroups[i].PendingAuthorized)
                        _selectedRolesScratch.Add(draft.RoleGroups[i].Role);
                }
                _vm.ApplyDraftAuthorizations(draft.DraftId, _selectedRolesScratch);
            }
        }

        if (draft.CanRebase)
        {
            UiLayout.SameLine();
            if (RepositoryUiPrimitives.DrawDangerAction(
                    _rebaseConfirmStates,
                    draft.DraftId,
                    App.Loc("content_packs.rebase_draft"), // 重新基于当前版本
                    App.Loc("content_packs.rebase_draft_confirm"), // 确认重新绑定
                    _clock.ElapsedMs))
            {
                _vm.RebaseDraft(draft.DraftId);
            }
            UiTooltip.ForLast(App.Loc("content_packs.rebase_draft_hint")); // 重绑会更新基包版本与哈希，并清空所有角色上的旧草稿授权。
        }

        UiLayout.SameLine();
        if (IslandButton.Draw("##cp-draft-open", App.Loc("content_packs.open_folder"), IslandButtonKind.Bordered, accent)) // 打开目录
            RepositoryUiPrimitives.TryOpenDirectory(draft.DirectoryPath, out _openDirError);

        UiLayout.SameLine();
        if (RepositoryUiPrimitives.DrawDangerAction(
                _deleteDraftConfirmStates,
                draft.DraftId,
                App.Loc("content_packs.delete_draft"), // 删除
                App.Loc("content_packs.delete_draft_confirm"), // 确认删除
                _clock.ElapsedMs))
        {
            _vm.DeleteDraft(draft.DraftId);
        }
    }

    private void DrawConflictsBody()
    {
        UiText.Label(App.Loc("content_packs.conflicts_section")); // 多源歧义冲突
        RepositoryUiPrimitives.DrawMutedWrapped(App.Loc("content_packs.conflict_hint")); // 多个已授权来源竞争同一键时不会自动择一，请显式指定首选来源。
        UiLayout.Spacer();

        var conflicts = _vm.Conflicts;
        if (conflicts.Count == 0)
        {
            UiBanner.Info(App.Loc("content_packs.no_conflicts")); // 当前没有多源歧义冲突
        }
        else
        {
            for (var i = 0; i < conflicts.Count; i++)
            {
                if (i > 0)
                    UiLayout.Spacer();
                var c = conflicts[i];
                using var scope = ImRaii.PushId($"cp_conflict_{c.DutyKey}_{c.Role}_{c.Variant}");
                UiText.Label($"{c.DutyKey} · {c.Role} · {c.Variant}");
                var autoLabel = App.Loc("content_packs.conflict_auto_default"); // 自动（回退官方）
                var preview = string.IsNullOrWhiteSpace(c.SelectedSourceId) ? autoLabel : c.SelectedSourceId;
                using (UiLayout.WithItemWidth(240f))
                {
                    UiSelect.Combo($"{App.Loc("content_packs.conflict_pick_source")}##cp-src-{c.DutyKey}-{c.Role}-{c.Variant}", preview, () => // 首选来源
                    {
                        if (UiSelect.Selectable(autoLabel, string.IsNullOrWhiteSpace(c.SelectedSourceId)))
                            _vm.SelectSource(c.DutyKey, c.Role, c.Variant, sourceId: null);
                        for (var j = 0; j < c.CandidateSourceIds.Count; j++)
                        {
                            var srcId = c.CandidateSourceIds[j];
                            if (UiSelect.Selectable(srcId, string.Equals(c.SelectedSourceId, srcId, StringComparison.OrdinalIgnoreCase)))
                                _vm.SelectSource(c.DutyKey, c.Role, c.Variant, srcId);
                        }
                    });
                }
            }
        }

        UiLayout.Divider();
        UiText.Label(App.Loc("content_packs.effective_section")); // 当前生效来源
        var effective = _vm.EffectiveSources;
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
        {
            UiText.Label(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.effective_summary"), // 共 {0} 条生效条目（显示前 {1} 条）
                _vm.TotalEffectiveSourceCount,
                effective.Count));
        }
        UiLayout.Spacer();

        for (var i = 0; i < effective.Count; i++)
        {
            var row = effective[i];
            var badgeText = row.OriginKind switch
            {
                ContentPackOriginKind.Official => App.Loc("content_packs.origin_official"), // 官方
                ContentPackOriginKind.Managed => App.Loc("content_packs.origin_managed"), // 受管
                ContentPackOriginKind.Draft => App.Loc("content_packs.origin_draft"), // 草稿
                _ => App.Loc("content_packs.origin_replay"), // 临时回放
            };
            var badgeColor = row.OriginKind switch
            {
                ContentPackOriginKind.Official => UiColors.Info,
                ContentPackOriginKind.Managed => UiColors.Accent(),
                ContentPackOriginKind.Draft => UiColors.Success,
                _ => UiColors.Warning,
            };
            StatusBadge.Draw(badgeText, badgeColor, $"##cp-eff-b-{i}");
            UiLayout.SameLine();
            UiText.Label($"{row.DutyKey} · {row.Role} · {row.Variant}  →  {row.SourceId}");
        }
    }

    private static RepositoryProbeVisualState MapProbeVisualState(ContentPackRepoProbeState state) => state switch
    {
        ContentPackRepoProbeState.Probing => RepositoryProbeVisualState.Probing,
        ContentPackRepoProbeState.Ready => RepositoryProbeVisualState.Ready,
        ContentPackRepoProbeState.Failed => RepositoryProbeVisualState.Failed,
        _ => RepositoryProbeVisualState.Idle,
    };

    private static bool RemotePackMatchesQuery(ContentPackRemoteEntry pack, ContentPackRepositorySourceSnapshot source, string query)
    {
        if (pack.PackId.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pack.Version.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (source.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (source.Index is { } idx
            && (idx.SourceId.Contains(query, StringComparison.OrdinalIgnoreCase)
                || idx.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        return false;
    }

    private static void DrawMetaRow(string label, string value)
    {
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label($"{label}:");
        UiLayout.SameLine();
        UiText.Label(value);
    }
}
