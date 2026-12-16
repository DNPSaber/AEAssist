using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Home;

// 首页显示战斗状态、快捷操作和系统健康。
[Module]
public class HomeModule : IModule
{
    internal const string DiscordInviteUrl = AboutPage.DiscordInviteUrl; // https://discord.gg/9zKsK9b6ba
    internal const string GitHubRepoUrl = AboutPage.GitHubRepoUrl; // https://github.com/AEAssistDev/AEAssist
    internal const string AfdianSponsorUrl = "https://ifdian.net/a/aeassist";

    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationManager _rotationManager;
    private readonly IMemApiClient _client;
    private readonly IMemApiData _data;
    private readonly IPotionItemResolver _potions;
    private readonly OnlineDataCenter _onlineData;
    private readonly IRotationUiService _rotationUiService;

    private uint _cachedPotionId;
    private string? _cachedPotionName;

    /// <summary>外部链接打开委托；测试环境可替换以避免真实拉起浏览器。</summary>
    internal Action<string> OpenUrl { get; set; } = AboutPage.OpenExternalUrl;

    public ModuleInfo Info { get; } = new("home", "module.home", ModuleOrder.Home, "");

    public HomeModule(
        ICombatRoutineService combatRoutine,
        RotationManager rotationManager,
        IMemApiClient client,
        IMemApiData data,
        IPotionItemResolver potions,
        OnlineDataCenter onlineData,
        IRotationUiService rotationUiService)
    {
        _combatRoutine = combatRoutine;
        _rotationManager = rotationManager;
        _client = client;
        _data = data;
        _potions = potions;
        _onlineData = onlineData;
        _rotationUiService = rotationUiService;
    }

    public void DrawContent()
    {
        UiSectionHeader.Draw(App.Loc("home.dashboard_title")); // 控制面板

        DrawCombatStatusCard();
        UiLayout.Spacer();
        DrawQuickActionsCard();
        UiLayout.Spacer();
        DrawSystemHealthCard();
    }

    public void OnSelected() { }
    public void OnDeselected() { }

    private void DrawCombatStatusCard()
    {
        new Card
        {
            Id = "home-combat-status",
            Label = App.Loc("home.card_combat_status"), // 战斗状态
            ContentsAction = () =>
            {
                var job = _client.CurrentJob;
                var jobText = job is { } currentJob ? currentJob.ToString() : App.Loc("home.job_none"); // 未登录 / 未知
                var acrText = _rotationManager.Snapshot.CurrentRotation?.DisplayName ?? App.Loc("combat.none"); // 无

                MetricGrid.MetricRow(App.Loc("home.job_label"), jobText); // 当前职业：
                MetricGrid.MetricRow(App.Loc("home.acr_label"), acrText, highlight: _rotationManager.Snapshot.CurrentRotation is not null); // 当前 ACR：

                UiLayout.Spacer();

                RotationPanel.DrawControlBar("home-state-bar", _combatRoutine);

                UiLayout.Spacer();
                DrawPotionIndicator(job);
            },
        }.Draw();
    }

    private void DrawPotionIndicator(AEAssist4.CombatRoutine.Contracts.JobId? job)
    {
        var stat = _potions.StatForJob(job);
        if (stat is null)
        {
            MetricGrid.MetricRow(App.Loc("home.potion_label"), App.Loc("home.potion_not_applicable")); // 当前职业不适用
            return;
        }

        var potionId = _potions.ResolveForJob(job);
        if (potionId is { } id && id > 0)
        {
            MetricGrid.MetricRow(App.Loc("home.potion_label"), ResolvePotionName(id), highlight: true);
            return;
        }

        UiText.Disabled(App.Loc("home.potion_label")); // 爆发药：
        UiLayout.SameLine(() => StatusBadge.Warning(App.Loc("home.potion_unset"))); // 未配置当前职业爆发药
    }

    private string ResolvePotionName(uint itemId)
    {
        if (_cachedPotionId == itemId && !string.IsNullOrEmpty(_cachedPotionName))
            return _cachedPotionName;

        var items = _data.GetPotionItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ItemId == itemId && !string.IsNullOrWhiteSpace(items[i].Name))
            {
                _cachedPotionId = itemId;
                _cachedPotionName = items[i].Name;
                return _cachedPotionName;
            }
        }

        return $"#{itemId}";
    }

    private void DrawQuickActionsCard()
    {
        new Card
        {
            Id = "home-quick-actions",
            Label = App.Loc("home.card_quick_actions"), // 快捷操作
            ContentsAction = () =>
            {
                var ui = _rotationUiService.Current;
                var hubOpen = ui?.OverlayLayout.HubOpen ?? false;
                var hubLabel = hubOpen
                    ? App.Loc("home.action_close_hub") // 关闭 ACR 总览
                    : App.Loc("home.action_open_hub"); // 打开 ACR 总览

                using (UiLayout.Disabled(ui is null))
                {
                    if (ScaledButton.Draw($"{hubLabel}##home-toggle-hub") && ui is not null)
                        ui.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(ui.OverlayLayout, !hubOpen));
                }

                if (ui is not null && ui.OverlayLayout.Panes.Count > 0)
                {
                    ImGui.SameLine();
                    var anyVisible = AnyOverlayPaneVisible(ui.OverlayLayout);
                    var overlayLabel = anyVisible
                        ? App.Loc("home.action_hide_overlays") // 隐藏浮层
                        : App.Loc("home.action_show_overlays"); // 显示浮层
                    if (ScaledButton.Draw($"{overlayLabel}##home-toggle-overlays"))
                        ui.ApplyOverlayLayout(SetAllOverlayPanesVisible(ui.OverlayLayout, !anyVisible));
                }

                ImGui.SameLine();
                var mainWindow = App.Resolve<MainWindow>();
                var settingsLabel = mainWindow.SettingsShowing
                    ? App.Loc("home.action_close_settings") // 关闭宿主设置
                    : App.Loc("home.action_open_settings"); // 打开宿主设置
                if (ScaledButton.Draw($"{settingsLabel}##home-open-settings"))
                    mainWindow.ToggleSettings();

                var peerLabel = App.Loc("home.action_query_waymark_peers"); // 查询同队AE用户
                var peerBtnWidth = ImGui.CalcTextSize(peerLabel).X + ImGui.GetStyle().FramePadding.X * 2f;
                if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + peerBtnWidth <= ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X)
                    ImGui.SameLine();

                if (ScaledButton.Draw($"{peerLabel}##home-query-waymark-peers"))
                    App.Resolve<WaymarkPeerDiscoveryService>().StartQuery();

                UiLayout.Divider();
                DrawQuickLinksRow();
            },
        }.Draw();
    }

    private void DrawQuickLinksRow()
    {
        var gap = UiColors.SpaceMd * ImGuiHelpers.GlobalScale;
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var usedW = 0f;

        DrawQuickLinkButton(
            "##home-link-discord",
            App.Loc("home.link_discord"), // Discord 服务器
            IslandGlyph.Discord,
            DiscordInviteUrl,
            UiColors.BrandDiscord,
            availW,
            gap,
            ref usedW);
        DrawQuickLinkButton(
            "##home-link-github",
            App.Loc("home.link_github"), // GitHub 仓库
            IslandGlyph.GitHub,
            GitHubRepoUrl,
            null,
            availW,
            gap,
            ref usedW);
        DrawQuickLinkButton(
            "##home-link-afdian",
            App.Loc("home.link_afdian"), // 爱发电赞助
            IslandGlyph.Sponsor,
            AfdianSponsorUrl,
            UiColors.BrandAfdian,
            availW,
            gap,
            ref usedW);
    }

    private void DrawQuickLinkButton(
        string id,
        string label,
        IslandGlyph glyph,
        string url,
        Vector4? tintColor,
        float availW,
        float gap,
        ref float usedW)
    {
        var btnWidth = IslandButton.MeasureLink(label).X;
        if (usedW > 0f)
        {
            if (usedW + gap + btnWidth <= availW)
            {
                ImGui.SameLine(0f, gap);
                usedW += gap;
            }
            else
            {
                usedW = 0f;
            }
        }

        if (IslandButton.Link(id, label, glyph, tintColor))
            OpenUrl(url);
        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(url);

        usedW += btnWidth;
    }

    private void DrawSystemHealthCard()
    {
        new Card
        {
            Id = "home-system-health",
            Label = App.Loc("home.card_system_health"), // 系统健康
            ContentsAction = () =>
            {
                UiText.Disabled(App.Loc("home.online_data_label")); // 在线数据：
                UiLayout.SameLine(DrawOnlineDataBadge);

                var snapshot = _rotationManager.Snapshot;
                var failedCount = CountFailedLoads(snapshot.Records);
                if (failedCount > 0)
                {
                    UiText.Disabled(App.Loc("home.acr_health_label")); // ACR 装载：
                    UiLayout.SameLine(() => StatusBadge.Warning(App.Loc("home.acr_load_failed_count", failedCount))); // {0} 个 ACR 加载失败
                }
                else
                {
                    MetricGrid.MetricRow(
                        App.Loc("home.acr_health_label"), // ACR 装载：
                        App.Loc("home.acr_health_ok", snapshot.LoadedRotationCount)); // 正常（已加载 {0} 个）
                }

                if (_rotationUiService.Current is { } currentUi && currentUi.OverlayLayout.Clickthrough)
                {
                    UiLayout.Spacer();
                    UiBanner.Warning(App.Loc("combat.overview_clickthrough_active")); // 浮层当前已开启鼠标穿透
                }
            },
        }.Draw();
    }

    private void DrawOnlineDataBadge()
    {
        var anyRefreshing = false;
        var anyHardFailure = false;
        var anyFailure = false;
        var anyChecked = false;
        var anyData = false;

        ObserveSnapshot(_onlineData.AoeActionsSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.TankDeathSentenceSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.InvincibleStatusSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.NoCastingStatusSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.MultiHitSharedVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.SharedDamageVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.SpreadDamageVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.TankBusterVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);

        if (anyRefreshing)
        {
            StatusBadge.Info(App.Loc("online_data.checking")); // 正在检查更新
            return;
        }

        if (anyHardFailure)
        {
            StatusBadge.Error(App.Loc("online_data.failed")); // 同步失败，暂无可用名单
            return;
        }

        if (anyFailure)
        {
            StatusBadge.Warning(App.Loc("online_data.cached_after_failure")); // 同步失败，正在使用上次有效名单
            return;
        }

        if (anyChecked)
        {
            StatusBadge.Success(App.Loc("online_data.synced")); // 已同步
            return;
        }

        if (anyData)
        {
            StatusBadge.Info(App.Loc("online_data.cached")); // 已读取本地缓存
            return;
        }

        StatusBadge.Info(App.Loc("online_data.waiting")); // 等待首次同步
    }

    private static void ObserveSnapshot<T>(
        OnlineResourceSnapshot<T> snapshot,
        ref bool anyRefreshing,
        ref bool anyHardFailure,
        ref bool anyFailure,
        ref bool anyChecked,
        ref bool anyData)
        where T : class
    {
        if (snapshot.IsRefreshing)
            anyRefreshing = true;
        if (snapshot.Failure is not null)
        {
            anyFailure = true;
            if (snapshot.Data is null)
                anyHardFailure = true;
        }
        if (snapshot.CheckedAtUtc.HasValue)
            anyChecked = true;
        if (snapshot.Data is not null)
            anyData = true;
    }

    private static int CountFailedLoads(IReadOnlyList<RotationLoadRecord> records)
    {
        var count = 0;
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].State == RotationLoadState.Failed)
                count++;
        }
        return count;
    }

    private static bool AnyOverlayPaneVisible(OverlayLayout layout)
    {
        for (var i = 0; i < layout.Panes.Count; i++)
        {
            if (layout.Panes[i].Visible)
                return true;
        }
        return false;
    }

    private static OverlayLayout SetAllOverlayPanesVisible(OverlayLayout layout, bool visible)
    {
        var updated = layout;
        for (var i = 0; i < layout.Panes.Count; i++)
            updated = OverlayLayoutEdit.Update(updated, layout.Panes[i].PaneKey, p => p with { Visible = visible });
        return updated;
    }
}
