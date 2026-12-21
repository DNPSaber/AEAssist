using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.Integrations;

// 主窗口「插件联动」模块：集中管理 BossModReborn 联动配置与实时状态，并展示所有自动生效的双向联动与 IPC 接口。
[Module]
internal sealed class IntegrationsModule : IModule
{
    private const float ControlWidth = 220f;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IMemApiData _data;
    private readonly IMemApiClient _client;
    private readonly ILocalization? _localization;
    private readonly ICombatRoutineService? _combatRoutine;

    private readonly string[] _tabLabels = new string[2];
    private readonly Action _drawBmrConfig;
    private readonly Action _drawBmrStatus;
    private readonly Action _drawBmrAuto;
    private readonly Action _drawHostIpc;
    private readonly Action _drawAcrIpc;

    private readonly Card _bmrConfigCard;
    private readonly Card _bmrStatusCard;
    private readonly Card _bmrAutoCard;
    private readonly Card _hostIpcCard;
    private readonly Card _acrIpcCard;

    private JobId? _cachedMovementJob;
    private string? _cachedMovementLanguage;
    private uint[] _cachedMovementActionIds = [];
    private string[] _cachedMovementLabels = [];
    private bool _hasCachedBmrStatus;
    private string? _cachedBmrLang;
    private BossModStatusSnapshot _cachedBmrStatus;
    private string _cachedBmrConnectedText = string.Empty;
    private string _cachedBmrFlagsText = string.Empty;
    private string _cachedBmrTimersText = string.Empty;
    private bool _changed;

    public IntegrationsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IMemApiData data,
        IMemApiClient client,
        ILocalization? localization = null,
        ICombatRoutineService? combatRoutine = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _data = data;
        _client = client;
        _localization = localization;
        _combatRoutine = combatRoutine;

        _drawBmrConfig = DrawBmrConfigContent;
        _drawBmrStatus = DrawBmrStatusContent;
        _drawBmrAuto = DrawBmrAutoContent;
        _drawHostIpc = DrawHostIpcContent;
        _drawAcrIpc = DrawAcrIpcContent;

        _bmrConfigCard = new Card { Id = "integrations-bmr-config", ContentsAction = _drawBmrConfig };
        _bmrStatusCard = new Card { Id = "integrations-bmr-status", ContentsAction = _drawBmrStatus };
        _bmrAutoCard = new Card { Id = "integrations-bmr-auto", ContentsAction = _drawBmrAuto };
        _hostIpcCard = new Card { Id = "integrations-host-ipc", ContentsAction = _drawHostIpc };
        _acrIpcCard = new Card { Id = "integrations-acr-ipc", ContentsAction = _drawAcrIpc };
    }

    public ModuleInfo Info { get; } = new("integrations", "module.integrations", ModuleOrder.Integrations); // 插件联动

    public void OnSelected() { }

    public void OnDeselected() { }

    public void DrawContent()
    {
        _changed = false;

        UiSectionHeader.Draw(App.Loc("module.integrations")); // 插件联动
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("integrations.subtitle")); // 插件联动副标题
        UiLayout.Spacer();

        _tabLabels[0] = App.Loc("integrations.tab_bmr"); // BossModReborn
        _tabLabels[1] = App.Loc("integrations.tab_ipc"); // IPC 与外部接口

        var activeTab = SegmentedTabs.Draw("##integrations-tabs", _tabLabels);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##integrations-page", activeTab);
        UiLayout.Spacer();

        if (activeTab == 0)
        {
            _bmrConfigCard.Draw();
            _bmrStatusCard.Draw();
            _bmrAutoCard.Draw();
        }
        else
        {
            _hostIpcCard.Draw();
            _acrIpcCard.Draw();
        }

        if (_changed)
            _configuration.Save(_pluginInterface);
    }

    // ════════════════════════════════════════════════════════════
    //  页签 0：BossModReborn
    // ════════════════════════════════════════════════════════════

    private void DrawBmrConfigContent()
    {
        var settings = _configuration.CombatRoutine;
        var status = _combatRoutine?.BossModStatus ?? default;

        UiText.Label(App.Loc("integrations.bmr_config_card")); // BossModReborn 联动设置
        UiLayout.SameLine();
        if (!settings.BossModIntegrationEnabled)
            StatusBadge.Info(App.Loc("integrations.bmr_badge_disabled")); // 已关闭
        else if (status.PluginLoaded)
            StatusBadge.Success(App.Loc("integrations.bmr_badge_connected")); // 已连接
        else
            StatusBadge.Warning(App.Loc("integrations.bmr_badge_not_loaded")); // 未检测到插件
        UiLayout.Divider();

        var bmrEnabled = settings.BossModIntegrationEnabled;
        if (ConfigCheckbox.Draw(App.Loc("actions.bmr_enabled"), ref bmrEnabled)) // 启用 BossModReborn 实时联动
        {
            settings.BossModIntegrationEnabled = bmrEnabled;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.bmr_enabled_hint")); // 启用 BossModReborn 实时联动说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.BossModIntegrationEnabled))
        {
            var presetPositionalBridge = settings.BossModPresetPositionalBridge;
            if (ConfigCheckbox.Draw(App.Loc("integrations.bmr_preset_positional"), ref presetPositionalBridge)) // 通过 BMR 预设驱动自动身位
            {
                settings.BossModPresetPositionalBridge = presetPositionalBridge;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("integrations.bmr_preset_positional_hint")); // 通过 BMR 预设驱动自动身位说明

            var raidwideLead = settings.EffectiveBossModRaidwideLeadSeconds;
            using (UiLayout.WithItemWidth(ControlWidth))
            {
                if (UiInput.SliderFloat(App.Loc("actions.bmr_raidwide_lead"), ref raidwideLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s")) // 团伤预测提前窗（秒）
                {
                    settings.BossModRaidwideLeadSeconds = Math.Clamp(
                        raidwideLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_raidwide_lead_hint")); // 团伤预测提前窗说明

            var tankbusterLead = settings.EffectiveBossModTankbusterLeadSeconds;
            using (UiLayout.WithItemWidth(ControlWidth))
            {
                if (UiInput.SliderFloat(App.Loc("actions.bmr_tankbuster_lead"), ref tankbusterLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s")) // 死刑预测提前窗（秒）
                {
                    settings.BossModTankbusterLeadSeconds = Math.Clamp(
                        tankbusterLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_tankbuster_lead_hint")); // 死刑预测提前窗说明

            var knockbackLead = settings.EffectiveBossModKnockbackLeadSeconds;
            using (UiLayout.WithItemWidth(ControlWidth))
            {
                if (UiInput.SliderFloat(App.Loc("actions.bmr_knockback_lead"), ref knockbackLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s")) // 防击退预测提前窗（秒）
                {
                    settings.BossModKnockbackLeadSeconds = Math.Clamp(
                        knockbackLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_knockback_lead_hint")); // 防击退预测提前窗说明

            var manualDashSafety = settings.BossModManualDashSafety;
            if (ConfigCheckbox.Draw(App.Loc("actions.bmr_manual_dash_safety"), ref manualDashSafety)) // 手动位移安全拦截
            {
                settings.BossModManualDashSafety = manualDashSafety;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_manual_dash_safety_hint")); // 手动位移安全拦截说明

            UiLayout.Spacer();
            UiText.Label(App.Loc("actions.bmr_skip_dash_safety_section")); // 跳过 BossModReborn 位移安全检查（当前职业）
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("actions.bmr_skip_dash_safety_hint")); // 跳过 BossModReborn 位移安全检查说明

            if (_client.CurrentJob is { } currentJob)
            {
                EnsureMovementLabels(currentJob);
                if (_cachedMovementActionIds.Length > 0)
                {
                    for (var i = 0; i < _cachedMovementActionIds.Length; i++)
                    {
                        var actionId = _cachedMovementActionIds[i];
                        var skipped = settings.IsDashSafetySkipped(actionId);
                        if (ConfigCheckbox.Draw(_cachedMovementLabels[i], ref skipped)
                            && settings.SetDashSafetySkipped(actionId, skipped))
                        {
                            _changed = true;
                        }
                    }
                }
                else
                {
                    using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                        UiText.Wrapped(App.Loc("integrations.bmr_skip_dash_empty")); // 当前职业暂无受位移安全检查管理的技能
                }
            }
            else
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("integrations.bmr_skip_dash_empty")); // 当前职业暂无受位移安全检查管理的技能
            }
        }
    }

    private void DrawBmrStatusContent()
    {
        var settings = _configuration.CombatRoutine;
        UiText.Label(App.Loc("actions.bmr_status_section")); // BossModReborn 实时状态
        UiLayout.Divider();

        var status = _combatRoutine?.BossModStatus ?? default;
        if (!settings.BossModIntegrationEnabled)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("actions.bmr_status_disabled")); // 联动已关闭
            return;
        }

        if (!status.PluginLoaded)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("actions.bmr_status_not_loaded")); // 未检测到 BossModReborn
            return;
        }

        EnsureBmrStatusText(status);
        UiText.Wrapped(_cachedBmrConnectedText);
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
        {
            UiText.Wrapped(_cachedBmrFlagsText);
            UiText.Wrapped(_cachedBmrTimersText);
        }
    }

    private void EnsureBmrStatusText(BossModStatusSnapshot status)
    {
        var lang = _localization?.CurrentLanguage ?? string.Empty;
        if (_hasCachedBmrStatus && _cachedBmrStatus == status && string.Equals(_cachedBmrLang, lang, StringComparison.Ordinal))
            return;

        _hasCachedBmrStatus = true;
        _cachedBmrStatus = status;
        _cachedBmrLang = lang;

        var moduleLabel = status.HasActiveModule
            ? (!string.IsNullOrWhiteSpace(status.ActiveModuleName)
                ? status.ActiveModuleName!
                : (status.ActiveModuleType ?? App.Loc("actions.bmr_status_module_none")))
            : App.Loc("actions.bmr_status_module_none"); // 无活跃模块
        _cachedBmrConnectedText = App.Loc("actions.bmr_status_connected", moduleLabel); // 联动状态与活跃模块

        var yes = App.Loc("actions.bmr_val_yes"); // 是
        var no = App.Loc("actions.bmr_val_no"); // 否
        var unknown = App.Loc("actions.bmr_val_unknown"); // 未知
        var none = App.Loc("actions.bmr_status_none"); // --
        var castLimit = status.MaxCastTimeMs is { } maxCast
            ? string.Create(CultureInfo.InvariantCulture, $"{maxCast}ms")
            : none;
        _cachedBmrFlagsText = App.Loc(
            "actions.bmr_status_flags",
            status.HoldCasts ? yes : no,
            status.ForceCancelCast ? yes : no,
            status.SuppressActions ? yes : no,
            status.SuppressTargetFacingActions ? yes : no,
            FormatOptionalBool(status.IsPositionSafe, yes, no, unknown),
            FormatOptionalBool(status.IsDashSafe, yes, no, unknown),
            status.ShouldCleansePlayers ? yes : no,
            castLimit); // 机制限制摘要

        var vulnerableText = status.NextVulnerableInMs == 0 && status.NextVulnerableEndInMs is > 0 and var vulnEnd
            ? string.Create(CultureInfo.InvariantCulture, $"0.0s ({vulnEnd / 1000.0:F1}s)")
            : FormatOptionalSeconds(status.NextVulnerableInMs, none);
        _cachedBmrTimersText = App.Loc(
            "actions.bmr_status_timers",
            FormatOptionalSeconds(status.RaidwideInMs, none),
            FormatOptionalSeconds(status.TankBusterInMs, none),
            FormatOptionalSeconds(status.KnockbackInMs, none),
            FormatOptionalSeconds(status.NextDowntimeInMs, none),
            vulnerableText); // 机制预测倒计时
    }

    private void DrawBmrAutoContent()
    {
        UiText.Label(App.Loc("integrations.bmr_auto_card")); // 自动联动能力（无需单独配置）
        UiLayout.Divider();
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("integrations.bmr_auto_hint")); // 开启后自动生效说明
        UiLayout.Spacer();
        UiText.Bullet(App.Loc("integrations.bmr_auto_movement"));    // 走位禁读条与读条上限
        UiText.Bullet(App.Loc("integrations.bmr_auto_cancel"));      // 强制断条与热病/冻结停手
        UiText.Bullet(App.Loc("integrations.bmr_auto_gaze"));        // 凝视方向防误触
        UiText.Bullet(App.Loc("integrations.bmr_auto_predictions")); // 团伤 / 死刑 / 击退预测
        UiText.Bullet(App.Loc("integrations.bmr_auto_dash"));        // 自动位移与脚下安全检查
        UiText.Bullet(App.Loc("integrations.bmr_auto_world_hints")); // 上天 / 易伤窗口与驱散提示
        UiText.Bullet(App.Loc("integrations.bmr_auto_positional"));  // 近战身位反向广播
    }

    // ════════════════════════════════════════════════════════════
    //  页签 1：IPC 与外部接口
    // ════════════════════════════════════════════════════════════

    private void DrawHostIpcContent()
    {
        UiText.Label(App.Loc("integrations.host_ipc_card")); // 对外提供的插件 IPC 接口
        UiLayout.SameLine();
        StatusBadge.Success(App.Loc("integrations.host_ipc_badge")); // 自动注册（无需配置）
        UiLayout.Divider();
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("integrations.host_ipc_hint")); // 启动后自动注册说明
        UiLayout.Spacer();
        UiText.Bullet(App.Loc("integrations.ipc_autorotation_active")); // AEAssist4.AutorotationActive
        UiText.Bullet(App.Loc("integrations.ipc_get_positional"));      // AEAssist4.GetDesiredPositional
        UiText.Bullet(App.Loc("integrations.ipc_positional_changed"));  // AEAssist4.DesiredPositionalChanged
        UiText.Bullet(App.Loc("integrations.ipc_trigger_no_casting"));  // AEAssist4.TriggerNoCasting
        UiText.Bullet(App.Loc("integrations.ipc_end_no_casting"));      // AEAssist4.EndNoCasting
        UiText.Bullet(App.Loc("integrations.ipc_trigger_face_away"));   // AEAssist4.TriggerFaceAway
        UiText.Bullet(App.Loc("integrations.ipc_end_face_away"));       // AEAssist4.EndFaceAway
    }

    private void DrawAcrIpcContent()
    {
        UiText.Label(App.Loc("integrations.acr_ipc_card")); // ACR 插件通信桥接
        UiLayout.SameLine();
        StatusBadge.Info(App.Loc("integrations.acr_ipc_badge")); // 宿主内置（无需配置）
        UiLayout.Divider();
        UiText.Wrapped(App.Loc("integrations.acr_ipc_desc")); // IHostIpc 能力说明
    }

    private void EnsureMovementLabels(JobId job)
    {
        var lang = _localization?.CurrentLanguage ?? string.Empty;
        if (_cachedMovementJob == job && string.Equals(_cachedMovementLanguage, lang, StringComparison.Ordinal))
            return;

        _cachedMovementJob = job;
        _cachedMovementLanguage = lang;
        var specs = MovementActionCatalog.ForJob(job);
        if (specs.IsEmpty)
        {
            _cachedMovementActionIds = [];
            _cachedMovementLabels = [];
            return;
        }

        var ids = new uint[specs.Length];
        var labels = new string[specs.Length];
        for (var i = 0; i < specs.Length; i++)
        {
            var id = specs[i].ActionId;
            ids[i] = id;
            var name = _data.GetActionName(id);
            labels[i] = !string.IsNullOrWhiteSpace(name)
                ? $"{name}##integrations-bmr-skip-dash-{id}"
                : $"#{id}##integrations-bmr-skip-dash-{id}";
        }
        _cachedMovementActionIds = ids;
        _cachedMovementLabels = labels;
    }

    private static string FormatOptionalBool(bool? value, string yes, string no, string unknown) => value switch
    {
        true => yes,
        false => no,
        null => unknown
    };

    private static string FormatOptionalSeconds(long? ms, string none) => ms is { } value
        ? string.Create(CultureInfo.InvariantCulture, $"{value / 1000.0:F1}s")
        : none;
}
