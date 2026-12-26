using AEAssist4.CombatRoutine.Repository;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine;

// RotationPanel 的时间轴仓库页签：填写 GitHub / Gitee 地址后自动检测清单、比对版本、下载安装，并可直接用编辑器打开。
internal sealed partial class RotationPanel
{
    private string _timelineRepoUrlInput = string.Empty;
    private string _timelineRepoLabelInput = string.Empty;
    private string? _timelineRepoAddError;
    private bool _timelineRepoInitialProbeTriggered;
    private readonly Dictionary<string, UiDangerButtonState> _timelineRepoRemoveStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UiDangerButtonState> _timelineRepoUninstallStates = new(StringComparer.Ordinal);

    /// <summary>绘制外部时间轴仓库管理界面。</summary>
    public void DrawTimelineRepositories()
    {
        if (_timelineRepositoryService is null)
            return;

        if (!_timelineRepoInitialProbeTriggered)
        {
            _timelineRepoInitialProbeTriggered = true;
            _timelineRepositoryService.ProbeAllSources();
        }

        var snapshot = _timelineRepositoryService.Snapshot;

        UiText.Disabled(App.Loc("combat.timeline_repo_root_label")); // 时间轴目录
        ImGui.SameLine(0f, 6f);
        UiText.EllipsisPath(_timelineRepositoryService.TimelinesRoot, MathF.Max(120f, ImGui.GetContentRegionAvail().X / Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale - 36f));
        ImGui.SameLine(0f, 6f);
        if (IslandButton.Icon("##tl-repo-copy-root", IslandGlyph.Copy, filled: false, App.Loc("combat.copy_path"), sideLogical: 22f)) // 复制路径
            ImGui.SetClipboardText(_timelineRepositoryService.TimelinesRoot);
        UiTooltip.ForLast(App.Loc("combat.copy_path")); // 复制路径

        if (ScaledButton.Draw(App.Loc("combat.repo_refresh_all"))) // 全部刷新
            _timelineRepositoryService.ProbeAllSources();

        UiLayout.SameLine(() =>
        {
            if (ScaledButton.Draw(App.Loc("combat.timeline_repo_open_folder"))) // 打开时间轴目录
                OpenTimelinesDirectory(_timelineRepositoryService.TimelinesRoot);
        });

        if (!string.IsNullOrWhiteSpace(_studioLaunchError))
            UiBanner.Error(_studioLaunchError);

        UiText.Disabled(App.Loc("combat.timeline_repo_effect_hint")); // 安装或更新后，下一次进入副本时生效。

        UiLayout.Divider();
        DrawAddTimelineRepositoryForm();
        UiLayout.Divider();

        if (snapshot.Sources.Count == 0)
        {
            UiText.Disabled(App.Loc("combat.timeline_repo_empty")); // 尚未配置外部时间轴仓库，请在上方填写 GitHub 或 Gitee 仓库地址。
            return;
        }

        DrawTimelineRepositoryTable(snapshot);
    }

    private void DrawAddTimelineRepositoryForm()
    {
        UiText.Label(SettingSearch.Label("combat.timeline_repo_add_title")); // 添加外部时间轴仓库

        UiLayout.Width(360f, () =>
        {
            _ = UiInput.Text(SettingSearch.Label("combat.timeline_repo_url_label") + "##ExternalTimelineRepoUrl", ref _timelineRepoUrlInput, 512); // 仓库地址
        });
        UiTooltip.ForLast(App.Loc("combat.timeline_repo_url_hint")); // 支持 GitHub / Gitee 仓库地址；仓库根目录需带 timeline-repo.json

        UiLayout.Width(240f, () =>
        {
            _ = UiInput.Text(SettingSearch.Label("combat.timeline_repo_name_label") + "##ExternalTimelineRepoLabel", ref _timelineRepoLabelInput, 64); // 备注名（可选）
        });

        if (ScaledButton.Draw(App.Loc("combat.timeline_repo_add_btn"))) // 添加并检测
        {
            if (_timelineRepositoryService!.AddSource(_timelineRepoUrlInput, _timelineRepoLabelInput, out var error))
            {
                _timelineRepoUrlInput = string.Empty;
                _timelineRepoLabelInput = string.Empty;
                _timelineRepoAddError = null;
            }
            else
            {
                _timelineRepoAddError = error;
            }
        }

        if (!string.IsNullOrWhiteSpace(_timelineRepoAddError))
            UiBanner.Error(TimelineUiLocalizer.LocalizeRepositoryError(_timelineRepoAddError, App.Loc));
    }

    private void DrawTimelineRepositoryTable(TimelineRepositorySnapshot snapshot)
    {
        using var table = ImRaii.Table("##TimelineRepos", 6,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_repo"));   // 仓库
        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_id"));     // 目录
        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_remote")); // 远端版本
        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_local"));  // 本地版本
        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_status")); // 状态
        ImGui.TableSetupColumn(App.Loc("combat.timeline_repo_col_actions")); // 操作
        ImGui.TableHeadersRow();

        foreach (var source in snapshot.Sources)
        {
            using var rowScope = ImRaii.PushId(source.Url);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            UiText.Label(source.GetDisplayName(CurrentUiLanguage));
            UiTooltip.ForLast(source.Url);

            ImGui.TableNextColumn();
            UiText.Label(string.IsNullOrWhiteSpace(source.RepositoryId) ? "-" : source.RepositoryId);

            ImGui.TableNextColumn();
            UiText.Label(FormatTimelineVersion(source.RemoteVersion));

            ImGui.TableNextColumn();
            UiText.Label(FormatTimelineVersion(source.LocalVersion));

            ImGui.TableNextColumn();
            DrawTimelineRepositoryStatus(source);

            ImGui.TableNextColumn();
            DrawTimelineRepositoryActions(source);
        }
    }

    private static string FormatTimelineVersion(string? version)
        => string.IsNullOrWhiteSpace(version) ? "-" : version;

    private static void DrawTimelineRepositoryStatus(TimelineRepositorySourceState source)
    {
        switch (source.State)
        {
            case TimelineRepositoryState.Probing:
                StatusBadge.Info(App.Loc("combat.timeline_repo_status_probing")); // 检测中…
                break;
            case TimelineRepositoryState.Installing:
                StatusBadge.Info(App.Loc("combat.timeline_repo_status_installing")); // 安装中…
                break;
            case TimelineRepositoryState.Ready:
                StatusBadge.Success(App.Loc("combat.timeline_repo_status_ready")); // 可安装
                break;
            case TimelineRepositoryState.Installed:
                StatusBadge.Success(App.Loc("combat.timeline_repo_status_installed")); // 已安装
                break;
            case TimelineRepositoryState.UpdateAvailable:
                StatusBadge.Warning(App.Loc("combat.timeline_repo_status_update")); // 可更新
                break;
            case TimelineRepositoryState.Failed:
                StatusBadge.Error(App.Loc("combat.timeline_repo_status_failed")); // 失败
                if (!string.IsNullOrWhiteSpace(source.Error))
                    UiTooltip.ForLast(TimelineUiLocalizer.LocalizeRepositoryError(source.Error, App.Loc));
                break;
            default:
                UiText.Disabled(App.Loc("combat.timeline_repo_status_idle")); // 未检测
                break;
        }
    }

    private void DrawTimelineRepositoryActions(TimelineRepositorySourceState source)
    {
        var busy = source.State is TimelineRepositoryState.Probing or TimelineRepositoryState.Installing;
        var canInstall = !busy
            && source.State is TimelineRepositoryState.Ready or TimelineRepositoryState.UpdateAvailable or TimelineRepositoryState.Installed
            && !string.IsNullOrWhiteSpace(source.RepositoryId);

        using (UiLayout.Disabled(!canInstall))
        {
            var label = source.Installed
                ? App.Loc("combat.timeline_repo_update")  // 更新
                : App.Loc("combat.timeline_repo_install"); // 安装
            if (ScaledButton.Draw(label))
                _timelineRepositoryService!.InstallSource(source.Url);
        }

        if (source.Installed)
        {
            UiLayout.SameLine(() =>
            {
                if (ScaledButton.Draw(App.Loc("combat.timeline_repo_open_editor"))) // 编辑器打开
                    OpenTimelineStudioForRepository(source.RepositoryId!);
            });

            UiLayout.SameLine(() =>
            {
                if (DrawDangerAction(
                        _timelineRepoUninstallStates,
                        source.Url,
                        App.Loc("combat.repo_uninstall"), // 卸载
                        App.Loc("combat.repo_uninstall_confirm"), // 确认卸载
                        NowMs()))
                {
                    _timelineRepositoryService!.Uninstall(source.RepositoryId!);
                }
            });
        }

        UiLayout.SameLine(() =>
        {
            if (DrawDangerAction(
                    _timelineRepoRemoveStates,
                    source.Url,
                    App.Loc("combat.repo_remove"), // 移除
                    App.Loc("combat.repo_remove_confirm"), // 确认移除
                    NowMs()))
            {
                _timelineRepositoryService!.RemoveSource(source.Url);
            }
        });
    }

    /// <summary>用时间轴编辑器打开指定仓库目录，并优先载入第一个副本轴文件。</summary>
    private void OpenTimelineStudioForRepository(string repositoryId)
    {
        var repositoryDirectory = _timelineRepositoryService?.ResolveRepositoryDirectory(repositoryId);
        if (string.IsNullOrWhiteSpace(repositoryDirectory) || !Directory.Exists(repositoryDirectory))
        {
            _studioLaunchError = App.Loc("combat.timeline_repo_dir_missing", repositoryId); // 仓库目录不存在：{0}
            return;
        }

        var encounter = FindFirstTimelineFile(Path.Combine(repositoryDirectory, "encounters"), "*.encounter.json");
        var job = encounter is null ? FindFirstTimelineFile(Path.Combine(repositoryDirectory, "jobs"), "*.job.json") : null;
        // 始终传顶层 Timelines/ 根目录作为 --timelines-dir，避免编辑器点击「部署」时嵌套写入 Timelines/<repoId>/local/。
        OpenTimelineStudioDirectory(_timelineRepositoryService!.TimelinesRoot, encounter, job);
    }

    private static string? FindFirstTimelineFile(string directory, string pattern)
    {
        if (!Directory.Exists(directory))
            return null;

        try
        {
            return Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories)
                .Order(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
