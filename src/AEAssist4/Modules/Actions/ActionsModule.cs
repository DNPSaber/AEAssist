using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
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
    private static readonly PelotonSceneScope[] PelotonScopes = Enum.GetValues<PelotonSceneScope>();
    private static readonly PotionStat[] PotionStats = Enum.GetValues<PotionStat>();

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IMemApiData _data;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiTextures _textures;
    private readonly IMemApiClient _client;
    private readonly IPotionItemResolver _potions;
    private readonly ICombatRoutineService? _combatRoutine;

    private readonly Action _drawActionControl;
    private readonly Action _drawItemControl;
    private readonly Action _drawInterruptCasting;
    private readonly Action _drawRecoveryHealing;
    private readonly Action _drawRaiseControl;
    private readonly Action _drawRaiseScopeOptions;
    private readonly Action _drawPelotonScopeOptions;
    private readonly Action _drawPotionOptions;
    private readonly string[] _potionComboLabels;
    private readonly string[] _potionComboCurrentLabels;
    private readonly Dictionary<uint, (string Name, uint ItemLevel, string Label)> _potionItemLabels = [];

    private string? _cachedPotionCurrentJobMarker;
    private string? _cachedPotionEntryTemplate;
    private CombatRoutineSettings? _activePotionSettings;
    private PotionStat _activePotionStat;
    private uint _activePotionChosen;

    private bool _actionControlExpanded;
    private bool _itemControlExpanded;
    private bool _interruptCastingExpanded;
    private bool _recoveryHealingExpanded;
    private bool _raiseControlExpanded;
    private bool _changed;

    private uint _cachedSummaryPotionId;
    private string? _cachedSummaryPotionName;

    public ActionsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IMemApiData data,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IMemApiClient client,
        IPotionItemResolver potions,
        ICombatRoutineService? combatRoutine = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _data = data;
        _icons = icons;
        _textures = textures;
        _client = client;
        _potions = potions;
        _combatRoutine = combatRoutine;

        _drawActionControl = DrawActionControlContent;
        _drawItemControl = DrawItemControlContent;
        _drawInterruptCasting = DrawInterruptCastingContent;
        _drawRecoveryHealing = DrawRecoveryHealingContent;
        _drawRaiseControl = DrawRaiseControlContent;
        _drawRaiseScopeOptions = DrawRaiseScopeOptions;
        _drawPelotonScopeOptions = DrawPelotonScopeOptions;
        _drawPotionOptions = DrawPotionOptions;
        _potionComboLabels = new string[PotionStats.Length];
        _potionComboCurrentLabels = new string[PotionStats.Length];
    }

    public ModuleInfo Info { get; } = new("actions", "module.actions", ModuleOrder.Actions); // 共通技能

    public void DrawContent()
    {
        _changed = false;

        PageScaffold.DrawHeader(App.Loc("module.actions"), App.Loc("actions.subtitle")); // 共通技能 / 副标题

        if (SettingSearch.Seeking)
        {
            switch (SettingSearch.CategoryKey)
            {
                case "actions.cat_action_control": _actionControlExpanded = true; break;
                case "actions.cat_item_control": _itemControlExpanded = true; break;
                case "actions.cat_interrupt_casting": _interruptCastingExpanded = true; break;
                case "actions.cat_recovery_healing": _recoveryHealingExpanded = true; break;
                case "actions.cat_raise_control": _raiseControlExpanded = true; break;
            }
        }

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

        if (_changed)
            _configuration.Save(_pluginInterface);
    }

    private void DrawActionControlContent()
    {
        var settings = _configuration.CombatRoutine;

        var disableAutoActionsInHighEnd = settings.DisableAutoActionsInHighEnd;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.disable_auto_actions_in_high_end"), ref disableAutoActionsInHighEnd)) // 高难环境自动无效化
        {
            settings.DisableAutoActionsInHighEnd = disableAutoActionsInHighEnd;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.disable_auto_actions_in_high_end_hint")); // 处于高难副本或强制高难模式时，自动盾姿、自动防击退与自动真北临时不生效。
        if (settings.DisableAutoActionsInHighEnd && _combatRoutine?.ReadHostDutyModeState().EffectiveIsHighEnd == true)
        {
            UiLayout.SameLine();
            StatusBadge.Warning(App.Loc("combat.override_highend_disabled")); // 高难已禁用
        }

        using (UiLayout.Indent())
        {
            var autoTankStance = settings.AutoTankStance;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_tank_stance"), ref autoTankStance)) // 自动盾姿
            {
                settings.AutoTankStance = autoTankStance;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.auto_tank_stance_hint")); // 坦克在 PvE 战斗内外自动开启盾姿。

            var autoAntiKnockback = settings.AutoAntiKnockback;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_anti_knockback"), ref autoAntiKnockback)) // 自动防击退
            {
                settings.AutoAntiKnockback = autoAntiKnockback;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.auto_anti_knockback_hint")); // 在副本战斗中收到机制避险或时间轴的击退预测时，自动使用亲疏自行或沉稳咏唱。

            var autoTrueNorth = settings.AutoTrueNorth;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_true_north"), ref autoTrueNorth)) // 自动真北
            {
                settings.AutoTrueNorth = autoTrueNorth;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.auto_true_north_hint")); // 近战即将打出身位技能且站位不对时，在 GCD 末段自动补真北（对所有近战 ACR 生效）。
        }

        UiLayout.Divider();

        var autoAutos = settings.AutoAutos;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_autos"), ref autoAutos)) // 自动平 A 管理
        {
            settings.AutoAutos = autoAutos;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_autos_hint")); // 开怪倒计时或停手机制期间自动关闭平 A，防止提前开怪或反伤。

        var autoPeloton = _combatRoutine?.IsAutoPelotonEnabled ?? settings.AutoPeloton;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_peloton"), ref autoPeloton)) // 自动速行
        {
            if (_combatRoutine is not null)
            {
                _combatRoutine.IsAutoPelotonEnabled = autoPeloton;
            }
            else
            {
                settings.AutoPeloton = autoPeloton;
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.auto_peloton_hint")); // 远敏在 PvE 脱战移动时自动开启速行（倒计时或已有效果时跳过）。

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!autoPeloton))
        {
            var selectedPelotonScope = settings.EffectivePelotonScope;
            var pelotonScopeLabel = SettingSearch.Label("actions.peloton_scope"); // 自动速行场景
            using (UiLayout.WithLabeledItemWidth(ControlWidth, pelotonScopeLabel))
                UiSelect.Combo(pelotonScopeLabel, PelotonScopeLabel(selectedPelotonScope), _drawPelotonScopeOptions);
            UiTooltip.ForLast(App.Loc("actions.peloton_scope_hint")); // 限定自动速行的生效场景，如仅在副本或迷宫内启用。
        }
    }

    private void DrawItemControlContent()
    {
        UiText.Label(SettingSearch.Label("config.potion_section")); // 爆发药
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("config.potion_hint")); // 爆发药说明
        UiLayout.Spacer();

        var currentJobStat = _potions.StatForJob(_client.CurrentJob);
        var settings = _configuration.CombatRoutine;
        EnsurePotionComboLabels();
        for (var i = 0; i < PotionStats.Length; i++)
        {
            var stat = PotionStats[i];
            DrawPotionCombo(settings, i, stat, stat == currentJobStat);
        }
    }

    private void EnsurePotionComboLabels()
    {
        var currentJobMarker = App.Loc("config.potion_current_job"); // （当前职业）
        var firstRaw = App.Loc(StatLabelKey(PotionStats[0]));
        if (string.Equals(_cachedPotionCurrentJobMarker, currentJobMarker, StringComparison.Ordinal)
            && _potionComboLabels[0] is { } existing
            && existing.StartsWith(firstRaw, StringComparison.Ordinal)
            && existing.Length == firstRaw.Length + StatComboSuffix(PotionStats[0]).Length)
        {
            return;
        }

        _cachedPotionCurrentJobMarker = currentJobMarker;
        for (var i = 0; i < PotionStats.Length; i++)
        {
            var stat = PotionStats[i];
            var raw = App.Loc(StatLabelKey(stat));
            var suffix = StatComboSuffix(stat);
            _potionComboLabels[i] = string.Concat(raw, suffix);
            _potionComboCurrentLabels[i] = string.Concat(raw, currentJobMarker, suffix);
        }
    }

    private void DrawInterruptCastingContent()
    {
        var settings = _configuration.CombatRoutine;

        var queueManual = settings.QueueManualActions;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.queue_manual"), ref queueManual)) // 手动技能插队
        {
            settings.QueueManualActions = queueManual;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.queue_manual_hint")); // 手动技能插队说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.QueueManualActions))
        {
            var clipGcdOnManualMovement = settings.ClipGcdOnManualMovement;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.clip_gcd_on_manual_movement"), ref clipGcdOnManualMovement)) // 位移技能允许卡 GCD
            {
                settings.ClipGcdOnManualMovement = clipGcdOnManualMovement;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.clip_gcd_on_manual_movement_hint")); // 开启手动技能插队后，前冲步、以太变移、回避跳跃、地狱入境、地狱出境与速涂可不等插入窗口立即释放（会推迟下一发 GCD）。
        }

        var autoInterrupt = settings.AutoInterrupt;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_interrupt"), ref autoInterrupt)) // 自动打断读条
        {
            settings.AutoInterrupt = autoInterrupt;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_interrupt_hint")); // 自动打断读条说明

        var castSettleHoldMs = settings.EffectiveCastSettleHoldMs;
        var castSettleLabel = SettingSearch.Label("actions.cast_settle_hold_ms"); // 断条防抖窗口（ms）
        using (UiLayout.WithLabeledItemWidth(ControlWidth, castSettleLabel))
        {
            if (UiInput.SliderInt(castSettleLabel, ref castSettleHoldMs, 0, CombatRoutineSettings.MaximumCastSettleHoldMs))
            {
                settings.CastSettleHoldMs = Math.Clamp(castSettleHoldMs, 0, CombatRoutineSettings.MaximumCastSettleHoldMs);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.cast_settle_hold_ms_hint")); // 断条防抖窗口说明

        var cancelCast = settings.CancelCastOnDeadTarget;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.cancel_cast_on_dead_target"), ref cancelCast)) // 自动打断无效目标读条
        {
            settings.CancelCastOnDeadTarget = cancelCast;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.cancel_cast_on_dead_target_hint")); // 自动打断无效目标读条说明

        var lockMovementWhileCasting = settings.LockMovementWhileCasting;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.lock_movement_while_casting"), ref lockMovementWhileCasting)) // 读条期间禁止移动
        {
            settings.LockMovementWhileCasting = lockMovementWhileCasting;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.lock_movement_while_casting_hint")); // 读条期间禁止移动说明
    }

    private void DrawRecoveryHealingContent()
    {
        var settings = _configuration.CombatRoutine;

        var autoCleanse = settings.AutoCleanse;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_cleanse"), ref autoCleanse)) // 自动康复
        {
            settings.AutoCleanse = autoCleanse;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_cleanse_hint")); // 治疗职业在 PvE 中自动对可驱散的小队成员使用康复；H1 按小队列表从上到下，H2 从下到上。

        var livingDeadGuard = settings.LivingDeadGuard;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.living_dead_guard"), ref livingDeadGuard)) // 行尸走肉保护
        {
            settings.LivingDeadGuard = livingDeadGuard;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.living_dead_guard_hint")); // 行尸走肉保护说明

        var hpThreshold = settings.EffectiveSecondWindHpThresholdPercent;
        var secondWindLabel = SettingSearch.Label("actions.second_wind_hp"); // 内丹血量阈值（%）
        using (UiLayout.WithLabeledItemWidth(ControlWidth, secondWindLabel))
        {
            if (UiInput.SliderInt(secondWindLabel, ref hpThreshold, 0, CombatRoutineSettings.MaximumSecondWindHpThresholdPercent))
            {
                settings.SecondWindHpThresholdPercent = Math.Clamp(hpThreshold, 0, CombatRoutineSettings.MaximumSecondWindHpThresholdPercent);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.second_wind_hp_hint")); // 内丹血量阈值说明

        var bloodbathThreshold = settings.EffectiveBloodbathHpThresholdPercent;
        var bloodbathLabel = SettingSearch.Label("actions.bloodbath_hp"); // 浴血血量阈值（%）
        using (UiLayout.WithLabeledItemWidth(ControlWidth, bloodbathLabel))
        {
            if (UiInput.SliderInt(bloodbathLabel, ref bloodbathThreshold, 0, CombatRoutineSettings.MaximumBloodbathHpThresholdPercent))
            {
                settings.BloodbathHpThresholdPercent = Math.Clamp(bloodbathThreshold, 0, CombatRoutineSettings.MaximumBloodbathHpThresholdPercent);
                _changed = true;
            }
        }
        UiTooltip.ForLast(App.Loc("actions.bloodbath_hp_hint")); // 战斗中血量不高于此比例且存在可攻击敌人时自动使用浴血（0 关闭）。

        var mpThreshold = settings.EffectiveLucidDreamingMpThresholdPercent;
        var lucidLabel = SettingSearch.Label("actions.lucid_dreaming_mp"); // 醒梦 MP 阈值（%）
        using (UiLayout.WithLabeledItemWidth(ControlWidth, lucidLabel))
        {
            if (UiInput.SliderInt(lucidLabel, ref mpThreshold, 0, CombatRoutineSettings.MaximumLucidDreamingMpThresholdPercent))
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
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.auto_raise"), ref autoRaise)) // 自动复活
        {
            settings.AutoRaise = autoRaise;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.auto_raise_hint")); // 自动复活说明

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.AutoRaise))
        {
            var selected = settings.EffectiveRaiseScope;
            var raiseScopeLabel = SettingSearch.Label("actions.raise_scope"); // 复活范围
            using (UiLayout.WithLabeledItemWidth(ControlWidth, raiseScopeLabel))
                UiSelect.Combo(raiseScopeLabel, RaiseScopeLabel(selected), _drawRaiseScopeOptions);

            var allowHardcast = settings.AllowHardcastRaise;
            if (ConfigCheckbox.Draw(SettingSearch.Label("actions.hardcast_raise"), ref allowHardcast)) // 允许读条复活
            {
                settings.AllowHardcastRaise = allowHardcast;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("actions.hardcast_raise_hint")); // 允许读条复活说明
        }

        var pauseOnRaiseDanger = settings.PauseOnRaiseDanger;
        if (ConfigCheckbox.Draw(SettingSearch.Label("actions.pause_on_raise_danger"), ref pauseOnRaiseDanger)) // 复活起身避险停手
        {
            settings.PauseOnRaiseDanger = pauseOnRaiseDanger;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("actions.pause_on_raise_danger_hint")); // 复活后持有无敌且脚下危险或即将迎来 AoE 时暂停释放技能，保留无敌时间；站位安全或无敌结束后自动恢复。
    }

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

    private void DrawPelotonScopeOptions()
    {
        var settings = _configuration.CombatRoutine;
        var selected = settings.EffectivePelotonScope;
        for (var i = 0; i < PelotonScopes.Length; i++)
        {
            var scope = PelotonScopes[i];
            if (UiSelect.Selectable(PelotonScopeLabel(scope), scope == selected) && scope != selected)
            {
                settings.PelotonScope = scope;
                _changed = true;
            }
        }
    }

    private void DrawPotionCombo(CombatRoutineSettings settings, int statIndex, PotionStat stat, bool isCurrentJobStat)
    {
        var label = isCurrentJobStat ? _potionComboCurrentLabels[statIndex] : _potionComboLabels[statIndex];
        var chosen = settings.PotionChoices.TryGetValue(stat, out var picked) ? picked : 0u;
        _activePotionSettings = settings;
        _activePotionStat = stat;
        _activePotionChosen = chosen;
        SettingSearch.Mark(StatLabelKey(stat));
        // 未展开下拉框时仅按 O(1) 单行查表解析预览名；真正展开时才加载全量爆发药列表。
        using (UiLayout.WithLabeledItemWidth(PotionComboWidth, label))
            UiSelect.Combo(label, ResolvePotionPreview(chosen), _drawPotionOptions);
    }

    private string ResolvePotionPreview(uint chosen)
    {
        if (chosen == 0)
            return App.Loc("config.potion_none"); // （未设置）
        var potion = _data.TryGetPotionItem(chosen);
        if (potion is { } found && !string.IsNullOrWhiteSpace(found.Name))
            return found.Name;
        return App.Loc("config.potion_unknown"); // （已失效，请重新选择）
    }

    private void DrawPotionOptions()
    {
        var settings = _activePotionSettings;
        if (settings is null)
            return;

        var items = _data.GetPotionItems();
        if (items.Count == 0)
        {
            UiText.Wrapped(App.Loc("config.potion_empty")); // 物品表里没有找到爆发药
            return;
        }

        var stat = _activePotionStat;
        var chosen = _activePotionChosen;
        if (UiSelect.Selectable($"{App.Loc("config.potion_none")}##0", chosen == 0)) // （未设置）
        {
            settings.PotionChoices[stat] = 0u;
            _changed = true;
        }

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
    }

    private bool DrawPotionRow(PotionItemInfo item, uint chosen)
    {
        var picked = item.ItemId == chosen;
        var label = ResolvePotionItemLabel(item);

        if (TryGetPotionIconHandle(item.ItemId) is { } handle)
        {
            UiImage.Scaled(handle, PotionIconSize);
            UiLayout.SameLine();
            return UiSelect.Selectable(label, picked);
        }

        return UiSelect.Selectable(label, picked);
    }

    private string ResolvePotionItemLabel(PotionItemInfo item)
    {
        var template = App.Loc("config.potion_entry"); // {0}（品级 {1}）
        if (!string.Equals(_cachedPotionEntryTemplate, template, StringComparison.Ordinal))
        {
            _cachedPotionEntryTemplate = template;
            _potionItemLabels.Clear();
        }

        if (_potionItemLabels.TryGetValue(item.ItemId, out var cached)
            && string.Equals(cached.Name, item.Name, StringComparison.Ordinal)
            && cached.ItemLevel == item.ItemLevel)
        {
            return cached.Label;
        }

        var label = $"{App.Loc("config.potion_entry", item.Name, item.ItemLevel)}##{item.ItemId}"; // {0}（品级 {1}）
        _potionItemLabels[item.ItemId] = (item.Name, item.ItemLevel, label);
        return label;
    }

    private ImTextureID? TryGetPotionIconHandle(uint itemId)
    {
        var iconId = _icons.GetPotionIconId(itemId);
        if (iconId <= 0)
            return null;
        if (_icons.GetIconTexture(iconId, out var wrap) && wrap is not null)
            return wrap.Handle;
        if (_textures.GetIcon((uint)iconId) is not { } icon)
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

        // O(1) 单行查表，避免打开「共通技能」页时全量扫描 4 万+ 行 Item 表。
        var potion = _data.TryGetPotionItem(id);
        _cachedSummaryPotionId = id;
        _cachedSummaryPotionName = potion is { } found && !string.IsNullOrWhiteSpace(found.Name) ? found.Name : null;
        return _cachedSummaryPotionName;
    }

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

    private static string PelotonScopeLabel(PelotonSceneScope scope) => scope switch
    {
        PelotonSceneScope.DutyOnly => App.Loc("actions.peloton_scope_duty_only"), // 仅副本内
        PelotonSceneScope.DungeonOnly => App.Loc("actions.peloton_scope_dungeon_only"), // 仅迷宫与深宫
        PelotonSceneScope.DutyAndFate => App.Loc("actions.peloton_scope_duty_and_fate"), // 副本与 FATE
        _ => App.Loc("actions.peloton_scope_all_pve") // 所有 PvE 场景
    };

    public void OnSelected() { }
    public void OnDeselected() { }
}
