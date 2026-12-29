using System.Diagnostics;
using System.Globalization;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ContentPacks.UI;

/// <summary>
/// 内容包管理面板（严格走 <c>AEAssist4.ImGuiEx</c>，零原生 ImGui 成对调用）：
/// 包含已安装包、本地稿、冲突与生效来源三子页签，支持本地导入、远程安装/更新、按角色授权与显式 Rebase。
/// </summary>
[Service]
internal sealed class ContentPacksPanel : IDisposable
{
    public const int SubTabInstalled = 0;
    public const int SubTabDrafts = 1;
    public const int SubTabConflicts = 2;

    private readonly ContentPacksViewModel _vm;
    private readonly IClock _clock;
    private readonly string[] _subTabLabels = new string[3];
    private readonly Dictionary<string, UiDangerButtonState> _uninstallConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _rebaseConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UiDangerButtonState> _deleteDraftConfirmStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _selectedRolesScratch = new(8);
    private readonly Card _cardScratch = new();
    private int _activeSubTab;
    private bool _disposed;

    /// <summary>构造内容包管理面板。</summary>
    public ContentPacksPanel(
        IContentPackRuntime runtime,
        IClock clock,
        IContentPackInstallService? installService = null,
        ICharacterIdentityProvider? characterIdentity = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _vm = new ContentPacksViewModel(runtime, installService, characterIdentity, static key => App.Loc(key));
    }

    /// <summary>当前激活子页签（0 = 已安装包，1 = 本地稿，2 = 冲突与来源）。</summary>
    public int ActiveSubTab => _activeSubTab;

    /// <summary>切换子页签。</summary>
    public void SelectSubTab(int tab) => _activeSubTab = Math.Clamp(tab, SubTabInstalled, SubTabConflicts);

    /// <summary>绘制内容包管理页面主体。</summary>
    public void DrawContent()
    {
        DrawPersistentBanners();
        DrawActionBar();

        _subTabLabels[0] = App.Loc("content_packs.tab_installed"); // 已安装包
        _subTabLabels[1] = App.Loc("content_packs.tab_drafts"); // 本地稿
        _subTabLabels[2] = App.Loc("content_packs.tab_conflicts"); // 冲突与来源
        SegmentedTabs.Draw("##cp-subtabs", _subTabLabels, ref _activeSubTab);
        UiLayout.Spacer();

        using var page = UiLayout.PageEnter("##cp-subtab-page", _activeSubTab);
        if (_activeSubTab == SubTabInstalled)
            DrawInstalledTab();
        else if (_activeSubTab == SubTabDrafts)
            DrawDraftsTab();
        else
            DrawConflictsTab();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _vm.Dispose();
    }

    private void DrawPersistentBanners()
    {
        if (_vm.HasTempReplayOverride)
        {
            UiBanner.Warning(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.banner_replay_override"), // 当前会话存在 {0} 项临时回放覆写，优先级高于受管包与本地稿。
                _vm.TempReplayOverrideCount));
            if (ScaledButton.Small($"{App.Loc("content_packs.clear_replay")}##cp-clear-replay")) // 清除临时覆写
                _vm.ClearTemporaryReplayOverrides();
            UiLayout.Spacer();
        }

        if (_vm.IsLoggedOut)
        {
            UiBanner.Info(App.Loc("content_packs.banner_logged_out")); // 当前未登录角色，所有授权开关已禁用（仅官方包生效）。
        }
        else
        {
            var cidText = ContentPackLifecycleService.FormatCharacterKey(_vm.CurrentContentId);
            UiBanner.Info(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.banner_character"), // 当前授权角色：{0}（授权仅对该角色生效）
                cidText));
        }

        if (_vm.HasLegacyLocalFolders)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("content_packs.banner_legacy_local")); // 检测到旧版 local 目录，不会自动加载
        }

        var job = _vm.JobStatus;
        if (job.State == ContentPackInstallJobState.Running)
        {
            UiLayout.Spacer();
            var pct = (int)Math.Clamp(job.Progress * 100f, 0f, 100f);
            UiBanner.Info(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_running"), // 后台任务执行中：{0} ({1}%)
                job.Target ?? job.Operation,
                pct));
        }
        else if (job.State == ContentPackInstallJobState.Failed && !string.IsNullOrWhiteSpace(job.Message))
        {
            UiLayout.Spacer();
            UiBanner.Error(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_failed"), // 操作失败：{0}
                job.Message));
        }
        else if (job.State == ContentPackInstallJobState.Succeeded && !string.IsNullOrWhiteSpace(job.Target))
        {
            UiLayout.Spacer();
            UiBanner.Info(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.job_succeeded"), // 操作完成：{0}
                job.Target));
        }

        if (!string.IsNullOrWhiteSpace(_vm.FeedbackMessage))
        {
            UiLayout.Spacer();
            if (_vm.FeedbackIsError)
                UiBanner.Error(_vm.FeedbackMessage);
            else
                UiBanner.Info(_vm.FeedbackMessage);
        }

        UiLayout.Spacer();
    }

    private void DrawActionBar()
    {
        var query = _vm.SearchQuery;
        if (UiSearchInput.Draw("##cp-search", App.Loc("content_packs.search_hint"), ref query)) // 搜索包 ID、草稿、副本键或来源...
            _vm.SearchQuery = query;

        UiLayout.Spacer();

        var localPath = _vm.LocalPathInput;
        using (UiLayout.WithItemWidth(340f))
        {
            if (UiInput.Text("##cp-local-path", ref localPath, maxLength: 512))
                _vm.LocalPathInput = localPath;
        }
        UiTooltip.ForLast(App.Loc("content_packs.local_path_hint")); // 输入 .zip 归档或含 pack.json 的本地目录路径
        UiLayout.SameLine();
        if (ScaledButton.Draw($"{App.Loc("content_packs.import_local")}##cp-import-local")) // 导入本地包
            _ = _vm.ImportLocalAsync();

        var remoteUrl = _vm.RemoteUrlInput;
        using (UiLayout.WithItemWidth(340f))
        {
            if (UiInput.Text("##cp-remote-url", ref remoteUrl, maxLength: 512))
                _vm.RemoteUrlInput = remoteUrl;
        }
        UiTooltip.ForLast(App.Loc("content_packs.remote_url_hint")); // 输入 HTTPS 归档 URL 或 aeassist4-pack-index-v1 索引地址
        UiLayout.SameLine();
        if (ScaledButton.Draw($"{App.Loc("content_packs.install_remote")}##cp-install-remote")) // 从远程安装
            _ = _vm.InstallRemoteAsync();
        UiLayout.SameLine();
        if (ScaledButton.Draw($"{App.Loc("content_packs.check_updates")}##cp-check-updates")) // 检查更新
            _ = _vm.CheckForUpdatesAsync();

        if (ScaledButton.Draw($"{App.Loc("content_packs.open_packs_dir")}##cp-open-packs")) // 打开 Packs 目录
            OpenFolder(_vm.PacksRoot);
        UiLayout.SameLine();
        if (ScaledButton.Draw($"{App.Loc("content_packs.refresh")}##cp-refresh")) // 刷新
            _vm.Refresh();

        UiLayout.Spacer();
    }

    private void DrawInstalledTab()
    {
        var packs = _vm.InstalledPacks;
        var hasManaged = false;
        for (var i = 0; i < packs.Count; i++)
        {
            var pack = packs[i];
            if (pack.IsOfficial)
                DrawOfficialPackCard(pack);
            else
            {
                hasManaged = true;
                DrawManagedPackCard(pack);
            }
        }

        if (!hasManaged)
        {
            UiEmptyState.Draw(App.Loc("content_packs.no_managed_packs")); // 尚未安装受管内容包，可导入本地包或远程安装
        }
    }

    private void DrawOfficialPackCard(ContentPackCardModel pack)
    {
        DrawCard("##cp-pack-_official", () =>
        {
            UiText.Label(pack.PackId);
            UiLayout.SameLine();
            StatusBadge.Info(App.Loc("content_packs.official_badge")); // 官方只读
            UiLayout.SameLine();
            if (pack.IntegrityValid)
                StatusBadge.Success(App.Loc("content_packs.integrity_ok")); // 校验通过
            else
                StatusBadge.Error(App.Loc("content_packs.integrity_invalid")); // 校验失败

            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("content_packs.official_summary")); // 内置只读基线，不可卸载或修改

            DrawMetaRow(App.Loc("content_packs.meta_version"), pack.Version); // 版本
            UiLayout.SameLine();
            DrawMetaRow(App.Loc("content_packs.meta_hash"), pack.ShortSha256); // 哈希
            UiLayout.SameLine();
            DrawMetaRow(App.Loc("content_packs.meta_entries"), pack.EntryCount.ToString(CultureInfo.InvariantCulture)); // 条目数
            if (!string.IsNullOrWhiteSpace(pack.IntegrityError))
                UiBanner.Error(pack.IntegrityError);
        });
    }

    private void DrawManagedPackCard(ContentPackCardModel pack)
    {
        var expanded = pack.Expanded;
        var summary = pack.HasUpdate && !string.IsNullOrWhiteSpace(pack.AvailableVersion)
            ? string.Format(CultureInfo.InvariantCulture, App.Loc("content_packs.update_available"), pack.AvailableVersion) // 可更新至 {0}
            : $"{pack.Version} · {pack.ShortSha256}";

        var iconColor = pack.IntegrityValid ? UiColors.Accent() : UiColors.Error;
        CollapsibleCard.Draw(
            $"##cp-pack-{pack.PackId}",
            pack.PackId,
            IslandGlyph.Database,
            iconColor,
            ref expanded,
            () => DrawManagedPackBody(pack),
            summary);

        if (expanded != pack.Expanded)
        {
            pack.Expanded = expanded;
            _vm.SetPackExpanded(pack.PackId, expanded);
        }
    }

    private void DrawManagedPackBody(ContentPackCardModel pack)
    {
        StatusBadge.Draw(App.Loc("content_packs.managed_badge"), UiColors.Accent()); // 受管包
        UiLayout.SameLine();
        if (pack.IntegrityValid)
            StatusBadge.Success(App.Loc("content_packs.integrity_ok")); // 校验通过
        else
            StatusBadge.Error(App.Loc("content_packs.integrity_invalid")); // 校验失败

        if (pack.HasUpdate && !string.IsNullOrWhiteSpace(pack.AvailableVersion))
        {
            UiLayout.SameLine();
            StatusBadge.Warning(string.Format(
                CultureInfo.InvariantCulture,
                App.Loc("content_packs.update_available"), // 可更新至 {0}
                pack.AvailableVersion));
        }

        DrawMetaRow(App.Loc("content_packs.meta_version"), pack.Version); // 版本
        UiLayout.SameLine();
        DrawMetaRow(App.Loc("content_packs.meta_source"), pack.SourceId); // 来源
        UiLayout.SameLine();
        DrawMetaRow(App.Loc("content_packs.meta_hash"), pack.ShortSha256); // 哈希
        UiLayout.SameLine();
        DrawMetaRow(App.Loc("content_packs.meta_entries"), pack.EntryCount.ToString(CultureInfo.InvariantCulture)); // 条目数

        if (!string.IsNullOrWhiteSpace(pack.IntegrityError))
            UiBanner.Error(pack.IntegrityError);

        if (pack.ContainsScripts)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("content_packs.script_warning")); // 含可执行 C# 脚本，仅在你信任该来源时授权。
        }

        UiLayout.Divider();
        UiText.Label(App.Loc("content_packs.roles_section")); // 按角色授权（当前角色）

        if (pack.RoleGroups.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(App.Loc("content_packs.no_role_entries")); // 该包不含可授权条目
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
                        UiTooltip.ForLast(App.Loc("content_packs.job_axis_scripts_hint")); // 允许编译 jobAxis.files[] 中折叠的阶段 C# 脚本，与 jobAxis JSON 数据授权相互独立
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
            if (ScaledButton.Draw($"{App.Loc("content_packs.apply_auth")}##cp-apply-{pack.PackId}")) // 应用授权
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
            if (ScaledButton.Draw($"{App.Loc("content_packs.revoke_all")}##cp-revoke-{pack.PackId}")) // 撤销全部
                _vm.RevokeAllPackAuthorizations(pack.PackId);
        }

        if (pack.HasUpdate)
        {
            UiLayout.SameLine();
            if (ScaledButton.Draw($"{App.Loc("content_packs.update_pack")}##cp-update-{pack.PackId}")) // 更新
                _ = _vm.UpdatePackAsync(pack.PackId);
        }

        UiLayout.SameLine();
        if (ScaledButton.Draw($"{App.Loc("content_packs.revalidate")}##cp-reval-{pack.PackId}")) // 重校验
            _vm.Refresh();

        UiLayout.SameLine();
        var uninstallState = GetConfirmState(_uninstallConfirmStates, pack.PackId);
        if (UiDangerButton.Draw(
                $"{App.Loc("content_packs.uninstall")}##cp-uninstall-{pack.PackId}", // 卸载
                $"{App.Loc("content_packs.uninstall_confirm")}##cp-uninstall-{pack.PackId}", // 确认卸载
                ref uninstallState,
                _clock.ElapsedMs))
        {
            _vm.UninstallPack(pack.PackId);
        }
        _uninstallConfirmStates[pack.PackId] = uninstallState;
        UiTooltip.ForLast(App.Loc("content_packs.uninstall_hint")); // 卸载会删除该受管包及全部角色授权，但会保留本地稿文件。
    }

    private void DrawDraftsTab()
    {
        var drafts = _vm.Drafts;
        if (drafts.Count == 0)
        {
            UiEmptyState.Draw(App.Loc("content_packs.no_drafts")); // 当前没有本地稿。
            return;
        }

        for (var i = 0; i < drafts.Count; i++)
            DrawDraftCard(drafts[i]);
    }

    private void DrawDraftCard(ContentPackDraftCardModel draft)
    {
        DrawCard($"##cp-draft-{draft.DraftId}", () =>
        {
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
                ? "content_packs.draft_compat_ok" // 兼容性检查通过（{0}/{1} 个文件存在于当前基包）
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
                UiBanner.Warning(App.Loc("content_packs.script_warning")); // 含可执行 C# 脚本，仅在你信任该来源时授权。

            var canAuthDraft = _vm.CanAuthorize && draft.Status == ContentPackDraftStatus.Active;
            if (draft.RoleGroups.Count > 0)
            {
                UiLayout.Divider();
                using (UiLayout.Disabled(!canAuthDraft))
                {
                    for (var i = 0; i < draft.RoleGroups.Count; i++)
                    {
                        var group = draft.RoleGroups[i];
                        var checkedVal = group.PendingAuthorized;
                        if (ConfigCheckbox.Draw($"{group.Role} ({group.EntryCount})##cp-draft-auth-{draft.DraftId}-{group.Role}", ref checkedVal))
                            group.PendingAuthorized = checkedVal;
                        if (string.Equals(group.Role, ContentPackAuthorizationScopes.JobAxisScripts, StringComparison.Ordinal))
                            UiTooltip.ForLast(App.Loc("content_packs.job_axis_scripts_hint")); // 允许编译 jobAxis.files[] 中折叠的阶段 C# 脚本，与 jobAxis JSON 数据授权相互独立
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
                if (ScaledButton.Draw($"{App.Loc("content_packs.apply_auth")}##cp-draft-apply-{draft.DraftId}")) // 应用授权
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
                var rebaseState = GetConfirmState(_rebaseConfirmStates, draft.DraftId);
                if (UiDangerButton.Draw(
                        $"{App.Loc("content_packs.rebase_draft")}##cp-draft-rebase-{draft.DraftId}", // 重新基于当前版本
                        $"{App.Loc("content_packs.rebase_draft_confirm")}##cp-draft-rebase-{draft.DraftId}", // 确认重新绑定
                        ref rebaseState,
                        _clock.ElapsedMs))
                {
                    _vm.RebaseDraft(draft.DraftId);
                }
                _rebaseConfirmStates[draft.DraftId] = rebaseState;
                UiTooltip.ForLast(App.Loc("content_packs.rebase_draft_hint")); // 重绑会更新基包版本与哈希，并清空所有角色上的旧草稿授权。
            }

            UiLayout.SameLine();
            if (ScaledButton.Draw($"{App.Loc("content_packs.open_folder")}##cp-draft-open-{draft.DraftId}")) // 打开目录
                OpenFolder(draft.DirectoryPath);

            UiLayout.SameLine();
            var deleteState = GetConfirmState(_deleteDraftConfirmStates, draft.DraftId);
            if (UiDangerButton.Draw(
                    $"{App.Loc("content_packs.delete_draft")}##cp-draft-delete-{draft.DraftId}", // 删除
                    $"{App.Loc("content_packs.delete_draft_confirm")}##cp-draft-delete-{draft.DraftId}", // 确认删除
                    ref deleteState,
                    _clock.ElapsedMs))
            {
                _vm.DeleteDraft(draft.DraftId);
            }
            _deleteDraftConfirmStates[draft.DraftId] = deleteState;
        });
    }

    private void DrawConflictsTab()
    {
        UiText.Label(App.Loc("content_packs.conflicts_section")); // 多源歧义冲突
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("content_packs.conflict_hint")); // 多个已授权来源竞争同一键时不会自动择一，请显式指定首选来源。
        UiLayout.Spacer();

        var conflicts = _vm.Conflicts;
        if (conflicts.Count == 0)
        {
            UiBanner.Info(App.Loc("content_packs.no_conflicts")); // 当前没有多源歧义冲突。
        }
        else
        {
            for (var i = 0; i < conflicts.Count; i++)
            {
                var c = conflicts[i];
                DrawCard($"##cp-conflict-{c.DutyKey}-{c.Role}-{c.Variant}", () =>
                {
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
                });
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

    private void DrawCard(string id, Action contents)
    {
        _cardScratch.Id = id;
        _cardScratch.Label = string.Empty;
        _cardScratch.ContentsAction = contents;
        _cardScratch.Draw();
    }

    private static void DrawMetaRow(string label, string value)
    {
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label($"{label}:");
        UiLayout.SameLine();
        UiText.Label(value);
    }

    private static UiDangerButtonState GetConfirmState(Dictionary<string, UiDangerButtonState> map, string key)
        => map.TryGetValue(key, out var state) ? state : default;

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
        }
    }
}
