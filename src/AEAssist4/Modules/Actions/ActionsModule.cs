using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.Actions;

// 主界面的框架级技能配置页；按 RSR 风格分五类折叠卡片展示，所有职业共用同一份配置。
[Module]
internal sealed class ActionsModule : IModule
{
    private const float ControlWidth = 220f;
    private const float PotionComboWidth = 320f;
    private const float PotionIconSize = 24f;

    private static readonly RaiseTargetScope[] RaiseScopes = Enum.GetValues<RaiseTargetScope>();
    private static readonly PotionStat[] PotionStats = Enum.GetValues<PotionStat>();

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IMemApiData _data;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiTextures _textures;
    private readonly IMemApiClient _client;
    private readonly IPotionItemResolver _potions;
    private readonly ILocalization? _localization;
    private readonly ICombatRoutineService? _combatRoutine;

    private readonly Action _drawActionControl;
    private readonly Action _drawItemControl;
    private readonly Action _drawInterruptCasting;
    private readonly Action _drawRecoveryHealing;
    private readonly Action _drawRaiseControl;
    private readonly Action _drawBossMod;
    private readonly Action _drawRaiseScopeOptions;

    private bool _actionControlExpanded;
    private bool _itemControlExpanded;
    private bool _interruptCastingExpanded;
    private bool _recoveryHealingExpanded;
    private bool _raiseControlExpanded;
    private bool _bossModExpanded;
    private bool _changed;

    private uint _cachedSummaryPotionId;
    private string? _cachedSummaryPotionName;
    private JobId? _cachedMovementJob;
    private string? _cachedMovementLanguage;
    private uint[] _cachedMovementActionIds = [];
    private string[] _cachedMovementLabels = [];

    public ActionsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IMemApiData data,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IMemApiClient client,
        IPotionItemResolver potions,
        ILocalization? localization = null,
        ICombatRoutineService? combatRoutine = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _data = data;
        _icons = icons;
        _textures = textures;
        _client = client;
        _potions = potions;
        _localization = localization;
        _combatRoutine = combatRoutine;

        _drawActionControl = DrawActionControlContent;
        _drawItemControl = DrawItemControlContent;
        _drawInterruptCasting = DrawInterruptCastingContent;
        _drawRecoveryHealing = DrawRecoveryHealingContent;
        _drawRaiseControl = DrawRaiseControlContent;
        _drawBossMod = DrawBossModContent;
        _drawRaiseScopeOptions = DrawRaiseScopeOptions;
    }

    public ModuleInfo Info { get; } = new("actions", "module.actions", ModuleOrder.Actions); // 共通技能

    public void DrawContent()
    {
        _changed = false;

        UiSectionHeader.Draw(App.Loc("module.actions")); // 共通技能
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("actions.subtitle")); // 共通技能副标题
        UiLayout.Spacer();

        CollapsibleCard.Draw(
            "##actions-cat-action",
            App.Loc("actions.cat_action_control"), // 动作使用与控制
            IslandGlyph.Bolt,
            UiColors.Warning,
            ref _actionControlExpanded,
            _drawActionControl);

        CollapsibleCard.Draw(
            "##actions-cat-items",
            App.Loc("actions.cat_item_control"), // 道具使用与控制
            IslandGlyph.Flask,
            UiColors.Info,
            ref _itemControlExpanded,
            _drawItemControl,
            ResolveCurrentPotionSummary());

        CollapsibleCard.Draw(
            "##actions-cat-interrupt",
            App.Loc("actions.cat_interrupt_casting"), // 动作拦截与读条
            IslandGlyph.Hand,
            UiColors.Error,
            ref _interruptCastingExpanded,
            _drawInterruptCasting);

        CollapsibleCard.Draw(
            "##actions-cat-recovery",
            App.Loc("actions.cat_recovery_healing"), // 治疗与恢复控制
            IslandGlyph.Heart,
            UiColors.Success,
            ref _recoveryHealingExpanded,
            _drawRecoveryHealing);

        CollapsibleCard.Draw(
            "##actions-cat-raise",
            App.Loc("actions.cat_raise_control"), // 复活使用与控制
            IslandGlyph.Ankh,
            UiColors.Highlight,
            ref _raiseControlExpanded,
            _drawRaiseControl);

        CollapsibleCard.Draw(
            "##actions-cat-bmr",
            App.Loc("actions.cat_bmr"), // BossModReborn 联动
            IslandGlyph.ExternalLink,
            UiColors.Info,
            ref _bossModExpanded,
            _drawBossMod);

        if (_changed)
            _configuration.Save(_pluginInterface);
    }

    private void DrawActionControlContent()
    {
        var settings = _configuration.CombatRoutine;

        var autoTankStance = settings.AutoTankStance;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_tank_stance"), ref autoTankStance)) // 自动盾姿
        {
            settings.AutoTankStance = autoTankStance;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_tank_stance_hint")); // 自动盾姿说明

        var autoAutos = settings.AutoAutos;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_autos"), ref autoAutos)) // 自动平 A 管理
        {
            settings.AutoAutos = autoAutos;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_autos_hint")); // 自动平 A 管理说明

        var autoPeloton = settings.AutoPeloton;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_peloton"), ref autoPeloton)) // 自动速行
        {
            settings.AutoPeloton = autoPeloton;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_peloton_hint")); // 自动速行说明

        var autoAntiKnockback = settings.AutoAntiKnockback;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_anti_knockback"), ref autoAntiKnockback)) // 自动防击退
        {
            settings.AutoAntiKnockback = autoAntiKnockback;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_anti_knockback_hint")); // 自动防击退说明

        if (_client.CurrentJob is { } currentJob)
        {
            EnsureMovementLabels(currentJob);
            if (_cachedMovementActionIds.Length > 0)
            {
                UiLayout.Spacer();
                UiText.Label(App.Loc("actions.bmr_skip_dash_safety_section")); // 跳过 BossModReborn 位移安全检查（当前职业）
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("actions.bmr_skip_dash_safety_hint")); // 跳过 BossModReborn 位移安全检查说明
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
        }
    }

    private void DrawItemControlContent()
    {
        UiText.Label(App.Loc("config.potion_section")); // 爆发药
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("config.potion_hint")); // 爆发药说明
        UiLayout.Spacer();

        var items = _data.GetPotionItems();
        if (items.Count == 0)
        {
            UiText.Wrapped(App.Loc("config.potion_empty")); // 物品表里没有找到爆发药
            return;
        }

        var currentJobStat = _potions.StatForJob(_client.CurrentJob);
        var settings = _configuration.CombatRoutine;
        for (var i = 0; i < PotionStats.Length; i++)
        {
            var stat = PotionStats[i];
            DrawPotionCombo(settings, stat, items, stat == currentJobStat);
        }
    }

    private void DrawInterruptCastingContent()
    {
        var settings = _configuration.CombatRoutine;

        var queueManual = settings.QueueManualActions;
        if (ConfigCheckbox.Draw(App.Loc("actions.queue_manual"), ref queueManual)) // 手动技能插队
        {
            settings.QueueManualActions = queueManual;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.queue_manual_hint")); // 手动技能插队说明

        var manualDashSafety = settings.BossModManualDashSafety;
        if (ConfigCheckbox.Draw(App.Loc("actions.bmr_manual_dash_safety"), ref manualDashSafety)) // 手动位移安全拦截
        {
            settings.BossModManualDashSafety = manualDashSafety;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.bmr_manual_dash_safety_hint")); // 手动位移安全拦截说明

        var autoInterrupt = settings.AutoInterrupt;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_interrupt"), ref autoInterrupt)) // 自动打断读条
        {
            settings.AutoInterrupt = autoInterrupt;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_interrupt_hint")); // 自动打断读条说明

        var castSettleHoldMs = settings.EffectiveCastSettleHoldMs;
        using (UiLayout.WithItemWidth(ControlWidth))
        {
            if (UiInput.SliderInt(App.Loc("actions.cast_settle_hold_ms"), ref castSettleHoldMs, 0, CombatRoutineSettings.MaximumCastSettleHoldMs)) // 断条防抖窗口（ms）
            {
                settings.CastSettleHoldMs = Math.Clamp(castSettleHoldMs, 0, CombatRoutineSettings.MaximumCastSettleHoldMs);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.cast_settle_hold_ms_hint")); // 断条防抖窗口说明

        var cancelCast = settings.CancelCastOnDeadTarget;
        if (ConfigCheckbox.Draw(App.Loc("actions.cancel_cast_on_dead_target"), ref cancelCast)) // 自动打断无效目标读条
        {
            settings.CancelCastOnDeadTarget = cancelCast;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.cancel_cast_on_dead_target_hint")); // 自动打断无效目标读条说明
    }

    private void DrawRecoveryHealingContent()
    {
        var settings = _configuration.CombatRoutine;

        var autoCleanse = settings.AutoCleanse;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_cleanse"), ref autoCleanse)) // 自动康复
        {
            settings.AutoCleanse = autoCleanse;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_cleanse_hint")); // 自动康复说明

        var hpThreshold = settings.EffectiveSecondWindHpThresholdPercent;
        using (UiLayout.WithItemWidth(ControlWidth))
        {
            if (UiInput.SliderInt(App.Loc("actions.second_wind_hp"), ref hpThreshold, 0, CombatRoutineSettings.MaximumSecondWindHpThresholdPercent)) // 内丹血量阈值（%）
            {
                settings.SecondWindHpThresholdPercent = Math.Clamp(hpThreshold, 0, CombatRoutineSettings.MaximumSecondWindHpThresholdPercent);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.second_wind_hp_hint")); // 内丹血量阈值说明

        var mpThreshold = settings.EffectiveLucidDreamingMpThresholdPercent;
        using (UiLayout.WithItemWidth(ControlWidth))
        {
            if (UiInput.SliderInt(App.Loc("actions.lucid_dreaming_mp"), ref mpThreshold, 0, CombatRoutineSettings.MaximumLucidDreamingMpThresholdPercent)) // 醒梦 MP 阈值（%）
            {
                settings.LucidDreamingMpThresholdPercent = Math.Clamp(mpThreshold, 0, CombatRoutineSettings.MaximumLucidDreamingMpThresholdPercent);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.lucid_dreaming_mp_hint")); // 醒梦 MP 阈值说明
    }

    private void DrawRaiseControlContent()
    {
        var settings = _configuration.CombatRoutine;

        var autoRaise = settings.AutoRaise;
        if (ConfigCheckbox.Draw(App.Loc("actions.auto_raise"), ref autoRaise)) // 自动复活
        {
            settings.AutoRaise = autoRaise;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_raise_hint")); // 自动复活说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.AutoRaise))
        {
            var selected = settings.EffectiveRaiseScope;
            using (UiLayout.WithItemWidth(ControlWidth))
                UiSelect.Combo(App.Loc("actions.raise_scope"), RaiseScopeLabel(selected), _drawRaiseScopeOptions); // 复活范围

            var allowHardcast = settings.AllowHardcastRaise;
            if (ConfigCheckbox.Draw(App.Loc("actions.hardcast_raise"), ref allowHardcast)) // 允许读条复活
            {
                settings.AllowHardcastRaise = allowHardcast;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.hardcast_raise_hint")); // 允许读条复活说明
        }
    }

    private void DrawBossModContent()
    {
        var settings = _configuration.CombatRoutine;

        var bmrEnabled = settings.BossModIntegrationEnabled;
        if (ConfigCheckbox.Draw(App.Loc("actions.bmr_enabled"), ref bmrEnabled)) // 启用 BossModReborn 联动
        {
            settings.BossModIntegrationEnabled = bmrEnabled;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.bmr_enabled_hint")); // 启用 BossModReborn 联动说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.BossModIntegrationEnabled))
        {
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
                    CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds, "%.1f s")) // 防击退提前窗（秒）
                {
                    settings.BossModKnockbackLeadSeconds = Math.Clamp(
                        knockbackLead, CombatRoutineSettings.MinimumBossModLeadSeconds, CombatRoutineSettings.MaximumBossModLeadSeconds);
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("actions.bmr_knockback_lead_hint")); // 防击退提前窗说明
        }

        UiLayout.Spacer();
        UiText.Label(App.Loc("actions.bmr_status_section")); // BossModReborn 实时状态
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

        var moduleLabel = status.HasActiveModule
            ? (!string.IsNullOrWhiteSpace(status.ActiveModuleName)
                ? status.ActiveModuleName!
                : (status.ActiveModuleType ?? App.Loc("actions.bmr_status_module_none")))
            : App.Loc("actions.bmr_status_module_none"); // 无活跃模块
        UiText.Wrapped(App.Loc("actions.bmr_status_connected", moduleLabel)); // 联动状态与活跃模块

        var yes = App.Loc("actions.bmr_val_yes"); // 是
        var no = App.Loc("actions.bmr_val_no"); // 否
        var unknown = App.Loc("actions.bmr_val_unknown"); // 未知
        var none = App.Loc("actions.bmr_status_none"); // --
        var castLimit = status.MaxCastTimeMs is { } maxCast
            ? string.Create(CultureInfo.InvariantCulture, $"{maxCast}ms")
            : none;
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
        {
            UiText.Wrapped(App.Loc(
                "actions.bmr_status_flags",
                status.HoldCasts ? yes : no,
                status.ForceCancelCast ? yes : no,
                status.SuppressActions ? yes : no,
                status.SuppressTargetFacingActions ? yes : no,
                FormatOptionalBool(status.IsPositionSafe, yes, no, unknown),
                FormatOptionalBool(status.IsDashSafe, yes, no, unknown),
                status.ShouldCleansePlayers ? yes : no,
                castLimit)); // 机制限制摘要

            var vulnerableText = status.NextVulnerableInMs == 0 && status.NextVulnerableEndInMs is > 0 and var vulnEnd
                ? string.Create(CultureInfo.InvariantCulture, $"0.0s ({vulnEnd / 1000.0:F1}s)")
                : FormatOptionalSeconds(status.NextVulnerableInMs, none);
            UiText.Wrapped(App.Loc(
                "actions.bmr_status_timers",
                FormatOptionalSeconds(status.RaidwideInMs, none),
                FormatOptionalSeconds(status.TankBusterInMs, none),
                FormatOptionalSeconds(status.KnockbackInMs, none),
                FormatOptionalSeconds(status.NextDowntimeInMs, none),
                vulnerableText)); // 机制预测倒计时
        }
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

    private void DrawRaiseScopeOptions()
    {
        var settings = _configuration.CombatRoutine;
        var selected = settings.EffectiveRaiseScope;
        for (var i = 0; i < RaiseScopes.Length; i++)
        {
            var scope = RaiseScopes[i];
            if (UiSelect.Selectable(RaiseScopeLabel(scope), scope == selected) && scope != selected)
            {
                settings.RaiseScope = scope;
                _changed = true;
            }
        }
    }

    private void DrawPotionCombo(CombatRoutineSettings settings, PotionStat stat, IReadOnlyList<PotionItemInfo> items, bool isCurrentJobStat)
    {
        var label = App.Loc(StatLabelKey(stat)); // 力量 / 敏捷 / 智力 / 意力
        if (isCurrentJobStat)
            label += App.Loc("config.potion_current_job"); // （当前职业）
        label += StatComboSuffix(stat);

        var chosen = settings.PotionChoices.TryGetValue(stat, out var picked) ? picked : 0u;
        using (UiLayout.WithItemWidth(PotionComboWidth))
        {
            UiSelect.Combo(label, PreviewOf(items, chosen), () =>
            {
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item.Stat != stat)
                        continue;
                    if (DrawPotionRow(item, chosen))
                    {
                        settings.PotionChoices[stat] = item.ItemId;
                        _changed = true;
                    }
                }
            });
        }
    }

    private bool DrawPotionRow(PotionItemInfo item, uint chosen)
    {
        var picked = item.ItemId == chosen;
        var label = $"{ItemLabel(item)}##{item.ItemId}";

        if (TryGetPotionIconHandle(item.ItemId) is { } handle)
        {
            var clicked = false;
            UiLayout.Row(
                () => UiImage.Scaled(handle, PotionIconSize),
                () => clicked = UiSelect.Selectable(label, picked));
            return clicked;
        }

        return UiSelect.Selectable(label, picked);
    }

    private ImTextureID? TryGetPotionIconHandle(uint itemId)
    {
        var iconId = _icons.GetPotionIconId(itemId);
        if (iconId <= 0 || _textures.GetIcon((uint)iconId) is not { } icon)
            return null;
        return new ImTextureID(icon.ImGuiHandle);
    }

    private string? ResolveCurrentPotionSummary()
    {
        var potionId = _potions.ResolveForJob(_client.CurrentJob);
        if (potionId is not { } id || id == 0)
            return null;
        if (_cachedSummaryPotionId == id)
            return _cachedSummaryPotionName;

        _cachedSummaryPotionId = id;
        _cachedSummaryPotionName = null;
        var items = _data.GetPotionItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ItemId == id && !string.IsNullOrWhiteSpace(items[i].Name))
            {
                _cachedSummaryPotionName = items[i].Name;
                break;
            }
        }

        return _cachedSummaryPotionName;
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
                ? $"{name}##actions-bmr-skip-dash-{id}"
                : $"#{id}##actions-bmr-skip-dash-{id}";
        }
        _cachedMovementActionIds = ids;
        _cachedMovementLabels = labels;
    }

    private static string PreviewOf(IReadOnlyList<PotionItemInfo> items, uint chosen)
    {
        if (chosen == 0)
            return App.Loc("config.potion_none"); // （未设置）
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ItemId == chosen)
                return items[i].Name;
        }

        return App.Loc("config.potion_unknown"); // （已失效，请重新选择）
    }

    private static string ItemLabel(PotionItemInfo item)
        => App.Loc("config.potion_entry", item.Name, item.ItemLevel); // {0}（品级 {1}）

    private static string StatLabelKey(PotionStat stat) => stat switch
    {
        PotionStat.Strength => "config.potion_str",
        PotionStat.Dexterity => "config.potion_dex",
        PotionStat.Intelligence => "config.potion_int",
        _ => "config.potion_mind"
    };

    private static string StatComboSuffix(PotionStat stat) => stat switch
    {
        PotionStat.Strength => "##actions-potion-str",
        PotionStat.Dexterity => "##actions-potion-dex",
        PotionStat.Intelligence => "##actions-potion-int",
        _ => "##actions-potion-mind"
    };

    private static string RaiseScopeLabel(RaiseTargetScope scope) => scope switch
    {
        RaiseTargetScope.PartyAndAlliance => App.Loc("actions.raise_scope_party_and_alliance"), // 复活小队和团队成员
        RaiseTargetScope.AllPlayers => App.Loc("actions.raise_scope_all_players"), // 复活所有人
        _ => App.Loc("actions.raise_scope_party_only") // 仅复活小队成员
    };

    public void OnSelected() { }
    public void OnDeselected() { }
}
