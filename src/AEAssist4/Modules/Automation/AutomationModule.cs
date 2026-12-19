using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Automation;

// 主窗口「任务」页面：按特殊副本玩法分页（蜃景幻界新月岛 / 特殊迷宫探索），使用浮岛卡片与折叠卡片集中配置技能开关与条件。
[Module]
internal sealed class AutomationModule : IModule
{
    private const float ActionIconSize = 20f;
    private const float SliderWidth = 200f;
    private const string PhantomJobIconAtlas = "ui/uld/MKDSupportJobIcon_hr1.tex";
    private const int PhantomJobAtlasCols = 5;
    private const int PhantomJobAtlasRows = 6;
    private const int PhantomJobAtlasCellCount = PhantomJobAtlasCols * PhantomJobAtlasRows;
    private const float PhantomJobAtlasInsetU = 1f / 280f;
    private const float PhantomJobAtlasInsetV = 1f / 336f;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IMemApiData _data;
    private readonly IMemApiAction? _actions;
    private readonly IMemApiIcon? _icons;

    private readonly string[] _tabLabels = new string[2];
    private readonly HashSet<uint> _expandedPhantomJobs = [];
    private readonly bool[] _variantExpanded = new bool[VariantActionCatalog.UiActions.Length];
    private uint? _lastAutoExpandedJob;
    private string _searchQuery = string.Empty;
    private bool _changed;

    public AutomationModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IMemApiData data,
        IMemApiAction? actions = null,
        IMemApiIcon? icons = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _data = data;
        _actions = actions;
        _icons = icons;
    }

    public ModuleInfo Info { get; } = new("automation", "module.automation", ModuleOrder.Automation); // 任务

    public void DrawContent()
    {
        _changed = false;
        var settings = _configuration.DutyActions;

        UiSectionHeader.Draw(App.Loc("module.automation")); // 任务
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("automation.subtitle")); // 副标题
        UiLayout.Spacer();

        _tabLabels[0] = App.Loc("automation.occult_crescent"); // 蜃景幻界新月岛
        _tabLabels[1] = App.Loc("automation.variant_dungeon"); // 特殊迷宫探索

        var activeTab = SegmentedTabs.Draw("##automation-tabs", _tabLabels);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##automation-page", activeTab);
        UiLayout.Spacer();

        if (activeTab == 0)
            DrawOccultTab(settings);
        else
            DrawVariantTab(settings);

        if (_changed)
            _configuration.Save(_pluginInterface);
    }

    // ════════════════════════════════════════════════════════════
    //  页签 0：蜃景幻界新月岛
    // ════════════════════════════════════════════════════════════

    private void DrawOccultTab(DutyActionSettings settings)
    {
        var currentRowId = DetectCurrentPhantomJobRowId();
        if (currentRowId is { } detected && detected != _lastAutoExpandedJob)
        {
            _lastAutoExpandedJob = detected;
            _expandedPhantomJobs.Add(detected);
        }

        new Card
        {
            Id = "automation-occult-header",
            ContentsAction = () =>
            {
                _changed |= ConfigCheckbox.Draw(
                    App.Loc("automation.occult_crescent.enabled"), // 自动使用辅助技能
                    settings.AutoUseOccultCrescentActions,
                    enabled => settings.AutoUseOccultCrescentActions = enabled);

                UiLayout.SameLine(() =>
                {
                    if (settings.AutoUseOccultCrescentActions)
                        StatusBadge.Success(App.Loc("automation.status_enabled")); // 已启用
                    else
                        StatusBadge.Info(App.Loc("automation.status_disabled")); // 已关闭
                });

                if (currentRowId is { } activeRowId)
                {
                    UiLayout.SameLine(() =>
                        StatusBadge.Info(App.Loc(
                            "automation.occult_crescent.equipped_badge",
                            App.Loc($"automation.phantom_job.{activeRowId}")))); // 当前装备：{0}
                }

                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.occult_crescent.help")); // 新月岛帮助说明

                UiLayout.Divider();
                _ = UiSearchInput.Draw("##AutomationPhantomSearch", App.Loc("automation.search_hint"), ref _searchQuery, 64, logicalWidth: 260f); // 搜索辅助职业或技能名称
                UiLayout.SameLine(() =>
                {
                    using (UiLayout.Disabled(_expandedPhantomJobs.Count == 0))
                    {
                        if (ScaledButton.Small(App.Loc("automation.collapse_all"))) // 全部折叠
                            _expandedPhantomJobs.Clear();
                    }
                });
            },
        }.Draw();

        var query = _searchQuery.Trim();
        var shownCount = 0;
        ImTextureID? phantomJobAtlas = _icons is not null
            && _icons.TryGetGameTexture(PhantomJobIconAtlas, out var atlasWrap)
            && atlasWrap is not null
            ? atlasWrap.Handle
            : null;

        using (UiLayout.Disabled(!settings.AutoUseOccultCrescentActions))
        {
            if (currentRowId is { } equippedId)
            {
                foreach (var job in OccultCrescentCatalog.Jobs)
                {
                    if (job.RowId != equippedId || !JobMatchesQuery(job, query))
                        continue;
                    shownCount++;
                    DrawPhantomJobCard(job, settings, isCurrentEquipped: true, phantomJobAtlas);
                    break;
                }
            }

            foreach (var job in OccultCrescentCatalog.Jobs)
            {
                if (currentRowId == job.RowId || !JobMatchesQuery(job, query))
                    continue;
                shownCount++;
                DrawPhantomJobCard(job, settings, isCurrentEquipped: false, phantomJobAtlas);
            }
        }

        if (shownCount == 0)
        {
            UiLayout.Spacer();
            UiText.Disabled(App.Loc("automation.no_matches")); // 没有匹配的辅助职业
        }
    }

    /// <summary>纯函数：按 MKDSupportJob 行号计算辅助职业图集内的裁剪 UV（5×6 网格，带 1px 防溢边）。</summary>
    internal static bool TryComputePhantomJobUv(uint rowId, out Vector2 uv0, out Vector2 uv1)
    {
        if (rowId >= PhantomJobAtlasCellCount)
        {
            uv0 = Vector2.Zero;
            uv1 = Vector2.One;
            return false;
        }

        var col = (int)(rowId % PhantomJobAtlasCols);
        var row = (int)(rowId / PhantomJobAtlasCols);
        uv0 = new Vector2(
            col / (float)PhantomJobAtlasCols + PhantomJobAtlasInsetU,
            row / (float)PhantomJobAtlasRows + PhantomJobAtlasInsetV);
        uv1 = new Vector2(
            (col + 1) / (float)PhantomJobAtlasCols - PhantomJobAtlasInsetU,
            (row + 1) / (float)PhantomJobAtlasRows - PhantomJobAtlasInsetV);
        return true;
    }

    private void DrawPhantomJobCard(PhantomJob job, DutyActionSettings settings, bool isCurrentEquipped, ImTextureID? phantomJobAtlas)
    {
        var enabledCount = 0;
        for (var i = 0; i < job.Actions.Length; i++)
        {
            if (settings.IsActionEnabled(job.Actions[i].Id))
                enabledCount++;
        }

        var totalCount = job.Actions.Length;
        var iconColor = isCurrentEquipped
            ? UiColors.Accent()
            : enabledCount == totalCount && totalCount > 0
                ? UiColors.Success
                : enabledCount > 0
                    ? UiColors.Warning
                    : UiColors.StateStopped;
        var summary = isCurrentEquipped
            ? App.Loc("automation.phantom_job.summary_equipped", enabledCount, totalCount) // 当前装备 · {0}/{1}
            : App.Loc("automation.phantom_job.summary_count", enabledCount, totalCount);   // {0}/{1}

        ImTextureID? iconTexture = null;
        Vector2? iconUv0 = null;
        Vector2? iconUv1 = null;
        if (phantomJobAtlas is { } atlas && TryComputePhantomJobUv(job.RowId, out var uv0, out var uv1))
        {
            iconTexture = atlas;
            iconUv0 = uv0;
            iconUv1 = uv1;
        }

        var expanded = _expandedPhantomJobs.Contains(job.RowId);
        CollapsibleCard.Draw(
            $"##phantom-job-{job.RowId}",
            App.Loc($"automation.phantom_job.{job.RowId}"), // 各辅助职业名称
            IslandGlyph.Bolt,
            iconColor,
            ref expanded,
            () => DrawPhantomJobBody(job, settings),
            summary,
            iconTexture: iconTexture,
            iconUv0: iconUv0,
            iconUv1: iconUv1);

        if (expanded)
            _expandedPhantomJobs.Add(job.RowId);
        else
            _expandedPhantomJobs.Remove(job.RowId);
    }

    private void DrawPhantomJobBody(PhantomJob job, DutyActionSettings settings)
    {
        var scale = ImGuiHelpers.GlobalScale;
        for (var i = 0; i < job.Actions.Length; i++)
        {
            if (i > 0)
            {
                UiLayout.Placeholder(new Vector2(1f, 2f * scale));
                UiLayout.Divider();
                UiLayout.Placeholder(new Vector2(1f, 2f * scale));
            }

            var action = job.Actions[i];
            using var actionId = ImRaii.PushId((int)action.Id);

            if (_icons is not null && _icons.GetActionTexture(action.Id, out var wrap) && wrap is not null)
            {
                UiImage.Scaled(wrap.Handle, ActionIconSize);
                ImGui.SameLine(0f, 6f * scale);
            }

            var name = _data.GetActionName(action.Id);
            var isActionEnabled = settings.IsActionEnabled(action.Id);
            _changed |= ConfigCheckbox.Draw(
                string.IsNullOrWhiteSpace(name) ? $"#{action.Id}" : name,
                isActionEnabled,
                enabled =>
                {
                    if (enabled)
                        settings.DisabledOccultCrescentActions.Remove(action.Id);
                    else
                        settings.DisabledOccultCrescentActions.Add(action.Id);
                });

            if (action.Id is 41636 or 46598)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.followups")); // 至少启用一种后续技能后才会自动发动。预言有落空风险。
            else if (action.Id is 41606 or 41631 or 41633 or 41635)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.consumable")); // 自动使用会消耗对应的辅助道具。
            else if (action.Id == 41640)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.starfall")); // 陨石会消耗自身最大体力的 90%。

            if (action.Options.Length > 0)
            {
                using (UiLayout.Indent())
                using (UiLayout.Disabled(!settings.IsActionEnabled(action.Id)))
                {
                    _changed |= DrawConditions(settings, action);
                }
            }
        }
    }

    // ════════════════════════════════════════════════════════════
    //  页签 1：特殊迷宫探索
    // ════════════════════════════════════════════════════════════

    private void DrawVariantTab(DutyActionSettings settings)
    {
        new Card
        {
            Id = "automation-variant-header",
            ContentsAction = () =>
            {
                _changed |= ConfigCheckbox.Draw(
                    App.Loc("automation.variant_dungeon.enabled"), // 自动使用多变技能
                    settings.AutoUseVariantActions,
                    enabled => settings.AutoUseVariantActions = enabled);

                UiLayout.SameLine(() =>
                {
                    if (settings.AutoUseVariantActions)
                        StatusBadge.Success(App.Loc("automation.status_enabled")); // 已启用
                    else
                        StatusBadge.Info(App.Loc("automation.status_disabled")); // 已关闭
                });

                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.help")); // 在特殊迷宫探索中自动使用已勾选的多变技能
            },
        }.Draw();

        using (UiLayout.Disabled(!settings.AutoUseVariantActions))
        {
            var actions = VariantActionCatalog.UiActions;
            for (var i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                var name = _data.GetActionName(action.ActionId);
                var label = string.IsNullOrWhiteSpace(name) ? $"#{action.ActionId}" : name;
                var enabled = settings.IsVariantActionEnabled(action.SettingsId);
                var (glyph, baseColor) = VariantVisuals(action.Kind);
                var iconColor = enabled ? baseColor : UiColors.StateStopped;
                var summary = VariantSummary(action.Kind, enabled, settings);
                ImTextureID? iconTexture = _icons is not null
                    && _icons.GetActionTexture(action.ActionId, out var wrap)
                    && wrap is not null
                    ? wrap.Handle
                    : null;

                CollapsibleCard.Draw(
                    $"##variant-{action.ActionId}",
                    label,
                    glyph,
                    iconColor,
                    ref _variantExpanded[i],
                    () => DrawVariantCardBody(action, settings),
                    summary,
                    iconTexture: iconTexture);
            }
        }
    }

    private void DrawVariantCardBody(VariantActionInfo action, DutyActionSettings settings)
    {
        using var actionId = ImRaii.PushId((int)action.ActionId);
        var enabled = settings.IsVariantActionEnabled(action.SettingsId);
        _changed |= ConfigCheckbox.Draw(
            $"{App.Loc("automation.variant_dungeon.enable_action")}##variant-enable-{action.ActionId}", // 启用
            enabled,
            next =>
            {
                if (next)
                    settings.DisabledVariantActions.Remove(action.SettingsId);
                else
                    settings.DisabledVariantActions.Add(action.SettingsId);
            });

        UiLayout.Divider();

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.IsVariantActionEnabled(action.SettingsId)))
        {
            _changed |= DrawVariantOptions(action, settings);
        }
    }

    private static bool DrawVariantOptions(VariantActionInfo action, DutyActionSettings settings)
    {
        var changed = false;
        switch (action.Kind)
        {
            case VariantActionKind.Cure:
                changed |= ConfigCheckbox.Draw(App.Loc("automation.variant_dungeon.cure_party"), // 可治疗队友
                    settings.VariantCureAllowParty, enabled => settings.VariantCureAllowParty = enabled);
                changed |= DrawVariantSlider("automation.variant_dungeon.cure_threshold", settings.EffectiveVariantCureHpPercent,
                    1, 100, value => settings.VariantCureHpPercent = value); // 目标生命不高于（%）时使用
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.cure_help")); // 多变治疗说明
                break;
            case VariantActionKind.Raise:
                changed |= ConfigCheckbox.Draw(App.Loc("automation.variant_dungeon.raise_hardcast"), // 允许硬读条复活
                    settings.VariantRaiseAllowHardcast, enabled => settings.VariantRaiseAllowHardcast = enabled);
                changed |= ConfigCheckbox.Draw(App.Loc("automation.variant_dungeon.raise_swiftcast"), // 使用即刻复活
                    settings.VariantRaiseUseSwiftcast, enabled => settings.VariantRaiseUseSwiftcast = enabled);
                changed |= ConfigCheckbox.Draw(
                    $"{App.Loc("automation.variant_dungeon.raise_limited")}##variant-raise-limited", // 允许使用限量复活 II（每场 1 次）
                    settings.VariantRaiseUseLimitedRaiseII,
                    enabled => settings.VariantRaiseUseLimitedRaiseII = enabled);
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.raise_help")); // 多变复活说明
                break;
            case VariantActionKind.Rampart:
                changed |= ConfigCheckbox.Draw(App.Loc("automation.variant_dungeon.rampart_aoe"), // 收到来袭 AOE / 死刑提示时使用
                    settings.VariantRampartUseOnAoe, enabled => settings.VariantRampartUseOnAoe = enabled);
                changed |= DrawVariantSlider("automation.variant_dungeon.rampart_hp", settings.EffectiveVariantRampartHpPercent,
                    0, 100, value => settings.VariantRampartHpPercent = value); // 额外按自身生命使用（%）
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.rampart_help")); // 多变铁壁说明
                break;
            case VariantActionKind.SpiritDart:
                changed |= DrawVariantSlider("automation.variant_dungeon.spirit_dart_remaining",
                    settings.EffectiveVariantSpiritDartRemainingMs, 0, 10_000,
                    value => settings.VariantSpiritDartRemainingMs = value); // 目标精神镖剩余低于（毫秒）
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.spirit_dart_help")); // 精神镖说明
                break;
            case VariantActionKind.EagleEyeShot:
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.eagle_eye_help")); // 锐眼追击说明
                break;
        }
        return changed;
    }

    private static (IslandGlyph Glyph, Vector4 Color) VariantVisuals(VariantActionKind kind) => kind switch
    {
        VariantActionKind.Rampart => (IslandGlyph.Hand, UiColors.Info),
        VariantActionKind.Cure => (IslandGlyph.Heart, UiColors.Success),
        VariantActionKind.Raise or VariantActionKind.RaiseIi => (IslandGlyph.Ankh, UiColors.Highlight),
        VariantActionKind.SpiritDart => (IslandGlyph.Flask, UiColors.Warning),
        _ => (IslandGlyph.Bolt, UiColors.Error),
    };

    private static string VariantSummary(VariantActionKind kind, bool enabled, DutyActionSettings settings)
    {
        if (!enabled)
            return App.Loc("automation.status_disabled"); // 已关闭

        return kind switch
        {
            VariantActionKind.Cure => App.Loc("automation.variant_dungeon.summary_hp", settings.EffectiveVariantCureHpPercent), // 已启用 · ≤{0}% HP
            VariantActionKind.Rampart when settings.EffectiveVariantRampartHpPercent > 0 =>
                App.Loc("automation.variant_dungeon.summary_hp", settings.EffectiveVariantRampartHpPercent), // 已启用 · ≤{0}% HP
            VariantActionKind.SpiritDart => App.Loc("automation.variant_dungeon.summary_ms", settings.EffectiveVariantSpiritDartRemainingMs), // 已启用 · <{0}ms
            _ => App.Loc("automation.status_enabled"), // 已启用
        };
    }

    private static bool DrawVariantSlider(string labelKey, int value, int min, int max, Action<int> set)
    {
        var updated = false;
        var current = value;
        using (UiLayout.WithItemWidth(SliderWidth))
        {
            updated = UiInput.SliderInt(App.Loc(labelKey), ref current, min, max);
        }
        if (!updated)
            return false;
        set(current);
        return true;
    }

    private bool JobMatchesQuery(PhantomJob job, string query)
    {
        if (query.Length == 0)
            return true;
        if (App.Loc($"automation.phantom_job.{job.RowId}").Contains(query, StringComparison.OrdinalIgnoreCase)) // 辅助职业名匹配
            return true;
        foreach (var action in job.Actions)
        {
            var name = _data.GetActionName(action.Id);
            if (!string.IsNullOrWhiteSpace(name) && name.Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private uint? DetectCurrentPhantomJobRowId()
    {
        if (_actions is null)
            return null;
        var slots = _actions.ReadPhantomActions();
        for (var i = 0; i < PhantomActionSlots.Count; i++)
        {
            var id = slots[i];
            if (id == 0)
                continue;
            if (FindJobRowIdForAction(id) is { } direct)
                return direct;
            var changed = _actions.CheckActionChange(id);
            if (changed != 0 && changed != id && FindJobRowIdForAction(changed) is { } adjusted)
                return adjusted;
        }
        return null;
    }

    private static uint? FindJobRowIdForAction(uint actionId)
    {
        foreach (var job in OccultCrescentCatalog.Jobs)
        {
            foreach (var action in job.Actions)
            {
                if (action.Id == actionId)
                    return job.RowId;
            }
        }
        return null;
    }

    public void OnSelected() { }
    public void OnDeselected() { }

    private static bool DrawConditions(DutyActionSettings settings, PhantomAction action)
    {
        var changed = false;
        var policy = action.Policy(settings);
        var all = settings.OccultCrescentConditions;
        foreach (var option in action.Options)
        {
            var value = policy[option.Key];
            if (!DrawOption(option, ref value))
                continue;
            if (value == option.Default)
            {
                if (all.TryGetValue(action.Id, out var overrides) && overrides.Remove(option.Key) && overrides.Count == 0)
                    all.Remove(action.Id);
            }
            else
            {
                if (!all.TryGetValue(action.Id, out var overrides))
                    all[action.Id] = overrides = [];
                overrides[option.Key] = Math.Clamp(value, option.Min, option.Max);
            }
            changed = true;
        }

        if (all.ContainsKey(action.Id) && ScaledButton.Small(App.Loc("automation.phantom_options.reset"))) // 恢复默认条件
            changed |= all.Remove(action.Id);
        return changed;
    }

    private static bool DrawOption(PhantomOptionDefinition option, ref int value)
    {
        var label = OptionLabel(option.Key);
        if (option.Min == 0 && option.Max == 1)
        {
            var enabled = value != 0;
            if (!ConfigCheckbox.Draw(label, enabled, selected => enabled = selected))
                return false;
            value = enabled ? 1 : 0;
            return true;
        }
        var updated = false;
        var current = value;
        using (UiLayout.WithItemWidth(SliderWidth))
        {
            updated = UiInput.SliderInt(label, ref current, option.Min, option.Max);
        }
        value = current;
        return updated;
    }

    private static string OptionLabel(PhantomActionOption option) => option switch
    {
        HpAtMost => App.Loc("automation.phantom_options.hp_at_most"), // HP 不高于（%）
        MpAtMost => App.Loc("automation.phantom_options.mp_at_most"), // MP 不高于（%）
        SelfOnly => App.Loc("automation.phantom_options.self_only"), // 只对自己施放
        OnlyInstant => App.Loc("automation.phantom_options.only_instant"), // 仅在瞬发时使用
        OnlyBoss => App.Loc("automation.phantom_options.only_boss"), // 只对首领使用
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };
}
