using AEAssist4.CombatRoutine.Repository;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine;

// RotationPanel 的外部 ACR 仓库页签：配置 GitHub/Gitee/直链仓库地址、按需探查清单、下载/更新/卸载并热重载 ACR。
internal sealed partial class RotationPanel
{
    private string _repoUrlInput = string.Empty;
    private string _repoLabelInput = string.Empty;
    private string _repoPackageSearch = string.Empty;
    private string? _repoAddError;
    private bool _repoInitialProbeTriggered;
    private readonly Dictionary<string, UiDangerButtonState> _removeSourceDangerStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UiDangerButtonState> _uninstallPkgDangerStates = new(StringComparer.Ordinal);
    private readonly List<AcrRepositoryPackage> _filteredRepoPackages = [];

    /// <summary>绘制外部 ACR 仓库管理与按需下载界面。</summary>
    public void DrawRepositories()
    {
        if (_repositoryService is null)
            return;

        if (!_repoInitialProbeTriggered)
        {
            _repoInitialProbeTriggered = true;
            _repositoryService.ProbeAllSources();
        }

        var snapshot = _repositoryService.Snapshot;
        var acrRoot = _rotationManager.AcrRootDirectory;

        UiText.Label(App.Loc("combat.acr_root", acrRoot)); // ACR 目录：{0}
        if (!string.IsNullOrWhiteSpace(_rotationManager.BundledAcrRootDirectory))
            UiText.Disabled(App.Loc("combat.acr_bundled_root", _rotationManager.BundledAcrRootDirectory)); // 内置 ACR 目录：{0}

        if (ScaledButton.Draw(App.Loc("combat.repo_refresh_all"))) // 全部刷新
            _repositoryService.ProbeAllSources();

        UiLayout.SameLine(() =>
        {
            if (ScaledButton.Draw(App.Loc("combat.repo_open_acr_dir"))) // 打开 ACR 目录
                OpenTimelinesDirectory(acrRoot);
        });

        UiLayout.Divider();
        DrawAddRepositoryForm();
        UiLayout.Divider();

        if (snapshot.Sources.Count == 0)
        {
            UiText.Disabled(App.Loc("combat.repo_empty")); // 尚未配置外部 ACR 仓库，请在上方填写 GitHub、Gitee 或清单地址。
            return;
        }

        _ = UiSearchInput.Draw("##RepoPackageSearch", App.Loc("combat.repo_search_hint"), ref _repoPackageSearch, 128, logicalWidth: 280f); // 搜索包名、职业或说明
        UiLayout.Spacer();

        var query = _repoPackageSearch.Trim();
        var shownSources = 0;
        foreach (var source in snapshot.Sources)
        {
            if (DrawRepositorySource(source, snapshot, query))
                shownSources++;
        }

        if (query.Length > 0 && shownSources == 0)
            UiText.Disabled(App.Loc("combat.repo_no_matches")); // 没有匹配搜索条件的 ACR 包
    }

    private void DrawAddRepositoryForm()
    {
        UiText.Label(SettingSearch.Label("combat.repo_add_title")); // 添加外部 ACR 仓库

        UiLayout.Width(360f, () =>
        {
            _ = UiInput.Text(SettingSearch.Label("combat.repo_url_label") + "##ExternalAcrRepoUrl", ref _repoUrlInput, 512); // 仓库地址
        });
        UiTooltip.ForLast(App.Loc("combat.repo_url_hint")); // 支持 GitHub、Gitee 仓库地址或直链 acr-repo.json

        UiLayout.Width(240f, () =>
        {
            _ = UiInput.Text(SettingSearch.Label("combat.repo_name_label") + "##ExternalAcrRepoLabel", ref _repoLabelInput, 64); // 备注名（可选）
        });

        if (ScaledButton.Draw(App.Loc("combat.repo_add_btn"))) // 添加并探查
        {
            if (_repositoryService!.AddSource(_repoUrlInput, _repoLabelInput, out var error))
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
            UiBanner.Error(_repoAddError);
    }

    private bool DrawRepositorySource(AcrSourceSnapshot source, AcrRepositorySnapshot snapshot, string query)
    {
        List<AcrRepositoryPackage>? filtered = null;
        if (query.Length > 0 && source.Manifest is { Packages.Count: > 0 } m)
        {
            _filteredRepoPackages.Clear();
            for (var i = 0; i < m.Packages.Count; i++)
            {
                var pkg = m.Packages[i];
                if (PackageMatchesQuery(pkg, query))
                    _filteredRepoPackages.Add(pkg);
            }

            if (_filteredRepoPackages.Count == 0)
                return false;
            filtered = _filteredRepoPackages;
        }

        using var scope = ImRaii.PushId(source.Url);
        UiLayout.TreeNode($"{source.Label}##source-node", () =>
        {
            UiText.Disabled(source.Url);
            UiLayout.SameLine(() => DrawSourceStatusBadge(source));
            using (UiLayout.Disabled(source.State == AcrSourceProbeState.Probing))
            {
                if (ScaledButton.Draw(App.Loc("combat.repo_refresh"))) // 刷新
                    _repositoryService!.ProbeSource(source.Url);
            }
            UiLayout.SameLine(() =>
            {
                if (DrawDangerAction(
                        _removeSourceDangerStates,
                        source.Url,
                        App.Loc("combat.repo_remove"), // 移除
                        App.Loc("combat.repo_remove_confirm"), // 确认移除
                        NowMs()))
                {
                    _repositoryService!.RemoveSource(source.Url);
                }
            });

            if (source.State == AcrSourceProbeState.Failed && !string.IsNullOrWhiteSpace(source.Error))
                StatusBadge.Error(source.Error);

            if (source.Manifest is not { } manifest)
                return;

            if (!string.IsNullOrWhiteSpace(manifest.Name) || !string.IsNullOrWhiteSpace(manifest.Author))
                UiText.Disabled($"{manifest.Name ?? source.Label} ({manifest.Author ?? "-"})");

            if (manifest.Packages.Count == 0)
            {
                UiText.Disabled(App.Loc("combat.repo_no_packages")); // 该仓库清单中没有可用的 ACR 包。
                return;
            }

            DrawRepositoryPackagesTable(source.Url, filtered ?? manifest.Packages, snapshot);
        }, ImGuiTreeNodeFlags.DefaultOpen);
        return true;
    }

    private static bool PackageMatchesQuery(AcrRepositoryPackage pkg, string query)
    {
        if (pkg.FolderName.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.DisplayName is not null && pkg.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pkg.Description is not null && pkg.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        for (var i = 0; i < pkg.Jobs.Count; i++)
        {
            if (pkg.Jobs[i].Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool DrawDangerAction(
        Dictionary<string, UiDangerButtonState> states,
        string key,
        string label,
        string confirmLabel,
        long nowMs)
    {
        states.TryGetValue(key, out var state);
        var confirmed = UiDangerButton.Draw(label, confirmLabel, ref state, nowMs);
        states[key] = state;
        return confirmed;
    }

    private void DrawRepositoryPackagesTable(
        string sourceUrl,
        IReadOnlyList<AcrRepositoryPackage> packages,
        AcrRepositorySnapshot snapshot)
    {
        using var table = ImRaii.Table("##RepoPackages", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("combat.repo_col_package")); // ACR 包
        ImGui.TableSetupColumn(App.Loc("combat.repo_col_jobs"));    // 职业
        ImGui.TableSetupColumn(App.Loc("combat.repo_col_version")); // 版本
        ImGui.TableSetupColumn(App.Loc("combat.repo_col_status"));  // 状态
        ImGui.TableSetupColumn(App.Loc("combat.repo_col_actions")); // 操作
        ImGui.TableHeadersRow();

        foreach (var pkg in packages)
        {
            using var rowScope = ImRaii.PushId(pkg.FolderName);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            UiText.Label(pkg.DisplayName ?? pkg.FolderName);
            if (!string.IsNullOrWhiteSpace(pkg.Description))
                UiTooltip.ForLast(pkg.Description);

            ImGui.TableNextColumn();
            UiText.Label(pkg.Jobs.Count > 0 ? string.Join(", ", pkg.Jobs) : "-");

            ImGui.TableNextColumn();
            var remoteVersion = string.IsNullOrWhiteSpace(pkg.Version) ? "-" : pkg.Version;
            var installed = snapshot.InstalledByFolder.TryGetValue(pkg.FolderName, out var inst) ? inst : null;
            if (installed is not null)
            {
                var localVersion = string.IsNullOrWhiteSpace(installed.Version) ? App.Loc("combat.repo_local_unknown_ver") : installed.Version; // 本地未知版本
                UiText.Label($"{remoteVersion} ({localVersion})");
            }
            else
            {
                UiText.Label(remoteVersion);
            }

            ImGui.TableNextColumn();
            var compatible = AcrRepositoryManifest.IsContractCompatible(pkg.ContractVersion);
            var op = snapshot.OperationsByFolder.TryGetValue(pkg.FolderName, out var opStatus) ? opStatus : null;
            var hasBundled = _rotationManager.HasBundledPackage(pkg.FolderName);
            DrawPackageStatusCell(compatible, installed, pkg.Version, op, hasBundled);

            ImGui.TableNextColumn();
            DrawPackageActionCell(sourceUrl, pkg, compatible, installed, op);
        }
    }

    private static void DrawSourceStatusBadge(AcrSourceSnapshot source)
    {
        switch (source.State)
        {
            case AcrSourceProbeState.Probing:
                StatusBadge.Info(App.Loc("combat.repo_status_probing")); // 探查中…
                break;
            case AcrSourceProbeState.Ready:
                StatusBadge.Success(App.Loc("combat.repo_status_ready", source.Manifest?.Packages.Count ?? 0)); // 就绪（{0} 个包）
                break;
            case AcrSourceProbeState.Failed:
                StatusBadge.Error(App.Loc("combat.repo_status_failed")); // 探查失败
                break;
            default:
                StatusBadge.Warning(App.Loc("combat.repo_status_idle")); // 未探查
                break;
        }
    }

    private static void DrawPackageStatusCell(
        bool compatible,
        AcrInstalledPackageInfo? installed,
        string? remoteVersion,
        AcrPackageOperationStatus? op,
        bool hasBundled)
    {
        if (op is { State: AcrPackageOperationState.Downloading })
        {
            StatusBadge.Info(App.Loc("combat.repo_op_downloading")); // 下载中…
            return;
        }

        if (op is { State: AcrPackageOperationState.Installing })
        {
            StatusBadge.Info(App.Loc("combat.repo_op_installing")); // 安装中…
            return;
        }

        if (op is { State: AcrPackageOperationState.Uninstalling })
        {
            StatusBadge.Info(App.Loc("combat.repo_op_uninstalling")); // 卸载中…
            return;
        }

        if (op is { State: AcrPackageOperationState.Failed })
        {
            StatusBadge.Error(App.Loc("combat.repo_op_failed")); // 失败
            if (!string.IsNullOrWhiteSpace(op.Error))
                UiTooltip.ForLast(op.Error);
            return;
        }

        if (!compatible)
        {
            StatusBadge.Error(App.Loc("combat.repo_incompatible")); // 契约不兼容
            return;
        }

        if (installed is null)
        {
            UiText.Disabled(App.Loc("combat.repo_not_installed")); // 未安装
            if (hasBundled)
                UiTooltip.ForLast(App.Loc("combat.repo_bundled_exists_hint")); // 同名内置 ACR 已存在，下载后将覆盖内置版本
            return;
        }

        if (!string.IsNullOrWhiteSpace(remoteVersion)
            && !string.IsNullOrWhiteSpace(installed.Version)
            && AcrRepositoryManifest.IsNewerVersion(remoteVersion, installed.Version))
        {
            StatusBadge.Warning(App.Loc("combat.repo_update_available")); // 可更新
            if (hasBundled)
                UiTooltip.ForLast(App.Loc("combat.repo_overrides_bundled_hint")); // 当前已覆盖同名内置 ACR，卸载后将恢复内置版本
            return;
        }

        StatusBadge.Success(App.Loc("combat.repo_installed")); // 已安装
        if (hasBundled)
            UiTooltip.ForLast(App.Loc("combat.repo_overrides_bundled_hint")); // 当前已覆盖同名内置 ACR，卸载后将恢复内置版本
    }

    private void DrawPackageActionCell(
        string sourceUrl,
        AcrRepositoryPackage pkg,
        bool compatible,
        AcrInstalledPackageInfo? installed,
        AcrPackageOperationStatus? op)
    {
        var busy = op is { State: AcrPackageOperationState.Downloading or AcrPackageOperationState.Installing or AcrPackageOperationState.Uninstalling };

        using (UiLayout.Disabled(busy || !compatible))
        {
            var actionLabel = installed is null
                ? App.Loc("combat.repo_download") // 下载
                : App.Loc("combat.repo_update");  // 更新
            if (ScaledButton.Draw(actionLabel))
                _repositoryService!.InstallPackage(sourceUrl, pkg.FolderName);
        }

        if (installed is not null)
        {
            UiLayout.SameLine(() =>
            {
                using var disabled = UiLayout.Disabled(busy);
                if (DrawDangerAction(
                        _uninstallPkgDangerStates,
                        pkg.FolderName,
                        App.Loc("combat.repo_uninstall"), // 卸载
                        App.Loc("combat.repo_uninstall_confirm"), // 确认卸载
                        NowMs()))
                {
                    _repositoryService!.UninstallPackage(pkg.FolderName);
                }
            });
        }
    }
}
