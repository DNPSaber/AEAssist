using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.Integrations;

// 自动身位提示状态枚举：用于区分开关未启、已让位、AI 未开启、移动已暂停、未选预设、就绪与未知降级。
internal enum BmrPositionalNoticeState : byte
{
    None = 0,
    Yielded = 1,
    AiOff = 2,
    MovementPaused = 3,
    NoPreset = 4,
    Ready = 5,
    Unknown = 6,
}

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
    private string[] _cachedMovementKeys = [];
    private bool _hasCachedBmrStatus;
    private string? _cachedBmrLang;
    private BossModStatusSnapshot _cachedBmrStatus;
    private BossModStatusSnapshot _currentBmrStatus;
    private string _cachedBmrConnectedText = string.Empty;
    private string _cachedBmrAiText = string.Empty;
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

    private int _activeTab;

    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, _tabLabels.Length - 1);

    public void DrawContent()
    {
        _changed = false;

        PageScaffold.DrawHeader(App.Loc("module.integrations"), App.Loc("integrations.subtitle")); // 插件联动 / 副标题

        _tabLabels[0] = App.Loc("integrations.tab_bmr"); // BossModReborn
        _tabLabels[1] = App.Loc("integrations.tab_ipc"); // IPC 与外部接口

        SegmentedTabs.Draw("##integrations-tabs", _tabLabels, ref _activeTab);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##integrations-page", _activeTab);
        UiLayout.Spacer();

        if (_activeTab == 0)
        {
            _currentBmrStatus = _combatRoutine?.BossModStatus ?? default;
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

    internal static BmrPositionalNoticeState EvaluatePositionalNotice(
        bool integrationEnabled,
        bool presetPositionalEnabled,
        bool yieldedToHostMovement,
        in BossModStatusSnapshot status)
    {
        if (!presetPositionalEnabled)
            return BmrPositionalNoticeState.None;
        if (!integrationEnabled)
            return BmrPositionalNoticeState.Unknown;
        if (yieldedToHostMovement)
            return BmrPositionalNoticeState.Yielded;
        if (!status.PluginLoaded || status.AiEnabled is null)
            return BmrPositionalNoticeState.Unknown;
        if (status.AiEnabled == false)
            return BmrPositionalNoticeState.AiOff;
        if (status.AiMovementPaused == true)
            return BmrPositionalNoticeState.MovementPaused;
        if (!status.UsesConfigPositionalBridge && string.IsNullOrWhiteSpace(status.ActivePresetName))
            return BmrPositionalNoticeState.NoPreset;
        return BmrPositionalNoticeState.Ready;
    }

    private void DrawBmrConfigContent()
    {
        var settings = _configuration.CombatRoutine;
        var status = _currentBmrStatus;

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
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.bmr_enabled"), ref bmrEnabled)) // 启用 BossModReborn 实时联动
        {
            settings.BossModIntegrationEnabled = bmrEnabled;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.bmr_enabled_hint")); // 启用 BossModReborn 实时联动说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.BossModIntegrationEnabled))
        {
            var presetPositionalBridge = settings.BossModPresetPositionalBridge;
            if (ConfigCheckbox.Draw(SettingSearch.Label("integrations.bmr_preset_positional"), ref presetPositionalBridge)) // 通过 BossModReborn 预设驱动自动身位
            {
                settings.BossModPresetPositionalBridge = presetPositionalBridge;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("integrations.bmr_preset_positional_hint")); // 将期望身位写入 BossModReborn 当前预设的「移动至指定身位」模块；需开启 BMR 的 AI 功能与自动移动，官方版还需关闭其身位跟随开关。
            var yieldedToHostMovement = (_configuration.Mechanics.Enabled && _configuration.Mechanics.ControlMovement)
                || _configuration.DutyFlow.Enabled;
            var notice = EvaluatePositionalNotice(
                settings.BossModIntegrationEnabled,
                settings.BossModPresetPositionalBridge,
                yieldedToHostMovement,
                in status);
            switch (notice)
            {
                case BmrPositionalNoticeState.Yielded:
                    UiLayout.SameLine();
                    StatusBadge.Info(App.Loc("integrations.bmr_positional_badge_yielded")); // 已让位
                    break;
                case BmrPositionalNoticeState.AiOff:
                    UiLayout.SameLine();
                    StatusBadge.Warning(App.Loc("integrations.bmr_positional_badge_ai_off")); // AI 未开启
                    break;
                case BmrPositionalNoticeState.MovementPaused:
                    UiLayout.SameLine();
                    StatusBadge.Warning(App.Loc("integrations.bmr_positional_badge_paused")); // 移动已暂停
                    break;
                case BmrPositionalNoticeState.NoPreset:
                    UiLayout.SameLine();
                    StatusBadge.Warning(App.Loc("integrations.bmr_positional_badge_no_preset")); // 未选预设
                    break;
                case BmrPositionalNoticeState.Ready:
                    UiLayout.SameLine();
                    StatusBadge.Success(App.Loc("integrations.bmr_positional_badge_ready")); // AI 已就绪
                    break;
            }
            if (notice is BmrPositionalNoticeState.Yielded
                or BmrPositionalNoticeState.AiOff
                or BmrPositionalNoticeState.MovementPaused
                or BmrPositionalNoticeState.NoPreset
                or BmrPositionalNoticeState.Unknown)
            {
                using (UiLayout.Indent())
                {
                    switch (notice)
                    {
                        case BmrPositionalNoticeState.Yielded:
                            UiBanner.Info(App.Loc("integrations.bmr_preset_positional_yielded_tip")); // 当前已开启机制避险移动或副本流程，BossModReborn 自动身位已自动让位暂停。
                            break;
                        case BmrPositionalNoticeState.AiOff:
                            UiBanner.Warning(App.Loc("integrations.bmr_preset_positional_ai_off_tip")); // 检测到 BossModReborn 的 AI 功能未开启，自动身位当前不会生效。请在 BMR 中开启 AI 或输入 /bmrai on。
                            break;
                        case BmrPositionalNoticeState.MovementPaused:
                            UiBanner.Warning(App.Loc("integrations.bmr_preset_positional_paused_tip")); // 检测到 BossModReborn 已暂停移动，自动身位当前不会走位，请在 BMR 中取消暂停移动。
                            break;
                        case BmrPositionalNoticeState.NoPreset:
                            UiBanner.Warning(App.Loc("integrations.bmr_preset_positional_no_preset_tip")); // BossModReborn 当前未选择预设，请在 BMR 中选用包含「移动至指定身位」模块的预设。
                            break;
                        case BmrPositionalNoticeState.Unknown:
                            UiBanner.Info(App.Loc("integrations.bmr_preset_positional_ai_tip")); // 需开启 BossModReborn 的 AI 功能与自动移动，并选用含「移动至指定身位」模块的预设才能生效。
                            break;
                    }
                }
            }

            var raidwideLead = settings.EffectiveBossModRaidwideLeadSeconds;
            var raidwideLabel = SettingSearch.Label("actions.bmr_raidwide_lead"); // 团伤预测提前窗（秒）
            using (UiLayout.WithLabeledItemWidth(ControlWidth, raidwideLabel))
            {
                if (UiInput.SliderFloat(raidwideLabel, ref raidwideLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s"))
                {
                    settings.BossModRaidwideLeadSeconds = Math.Clamp(
                        raidwideLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_raidwide_lead_hint")); // 团伤预测提前窗说明

            var tankbusterLead = settings.EffectiveBossModTankbusterLeadSeconds;
            var tankbusterLabel = SettingSearch.Label("actions.bmr_tankbuster_lead"); // 死刑预测提前窗（秒）
            using (UiLayout.WithLabeledItemWidth(ControlWidth, tankbusterLabel))
            {
                if (UiInput.SliderFloat(tankbusterLabel, ref tankbusterLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s"))
                {
                    settings.BossModTankbusterLeadSeconds = Math.Clamp(
                        tankbusterLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_tankbuster_lead_hint")); // 死刑预测提前窗说明

            var knockbackLead = settings.EffectiveBossModKnockbackLeadSeconds;
            var knockbackLabel = SettingSearch.Label("actions.bmr_knockback_lead"); // 防击退预测提前窗（秒）
            using (UiLayout.WithLabeledItemWidth(ControlWidth, knockbackLabel))
            {
                if (UiInput.SliderFloat(knockbackLabel, ref knockbackLead,
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s"))
                {
                    settings.BossModKnockbackLeadSeconds = Math.Clamp(
                        knockbackLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_knockback_lead_hint")); // 防击退预测提前窗说明

            var manualDashSafety = settings.BossModManualDashSafety;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.bmr_manual_dash_safety"), ref manualDashSafety)) // 手动位移安全拦截
            {
                settings.BossModManualDashSafety = manualDashSafety;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_manual_dash_safety_hint")); // 手动位移安全拦截说明

            UiLayout.Spacer();
            UiText.Label(SettingSearch.Label("actions.bmr_skip_dash_safety_section")); // 跳过 BossModReborn 位移安全检查（当前职业）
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
                        SettingSearch.Mark(_cachedMovementKeys[i]);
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

        var status = _currentBmrStatus;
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
            UiText.Wrapped(_cachedBmrAiText);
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
        var aiLabel = status.AiEnabled switch
        {
            true => App.Loc("actions.bmr_val_on"), // 已开启
            false => App.Loc("actions.bmr_val_off"), // 未开启
            null => unknown,
        };
        var presetLabel = string.IsNullOrWhiteSpace(status.ActivePresetName)
            ? none
            : status.ActivePresetName!;
        _cachedBmrAiText = App.Loc(
            "actions.bmr_status_ai",
            aiLabel,
            FormatOptionalBool(status.AiMovementPaused, yes, no, unknown),
            presetLabel); // AI 状态：{0} | 移动暂停：{1} | 当前预设：{2}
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
        UiText.Bullet(App.Loc("integrations.bmr_auto_positional"));  // 近战身位广播：实时告知 BossModReborn 下一个身位需求（背/侧），配合 BMR 的 AI 自动走位。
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
            _cachedMovementKeys = [];
            return;
        }

        var ids = new uint[specs.Length];
        var labels = new string[specs.Length];
        var keys = new string[specs.Length];
        for (var i = 0; i < specs.Length; i++)
        {
            var id = specs[i].ActionId;
            ids[i] = id;
            keys[i] = ModuleSearchItems.ActionKey(id);
            var name = _data.GetActionName(id);
            labels[i] = !string.IsNullOrWhiteSpace(name)
                ? $"{name}##integrations-bmr-skip-dash-{id}"
                : $"#{id}##integrations-bmr-skip-dash-{id}";
        }
        _cachedMovementActionIds = ids;
        _cachedMovementLabels = labels;
        _cachedMovementKeys = keys;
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
