using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Automation;

/// <summary>主窗口「任务」页面：按特殊副本玩法分页（蜃景幻界新月岛 / 特殊迷宫探索），使用浮岛卡片与折叠卡片集中配置技能开关与条件。</summary>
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
    private readonly IMemApiClient? _client;

    private readonly string[] _tabLabels = new string[2];
    private readonly Card _occultHeaderCard;
    private readonly Card _variantHeaderCard;
    private readonly PhantomJobUiState[] _phantomJobStates;
    private readonly VariantActionUiState[] _variantStates;
    private readonly int[] _visiblePhantomIndices;
    private int _visiblePhantomCount;

    private uint? _lastAutoExpandedJob;
    private uint? _activeCurrentRowId;
    private uint? _cachedVisibleRowId;
    private string _searchQuery = string.Empty;
    private string? _cachedSearchQuery;
    private string? _cachedOccultLangToken;
    private string? _cachedEquippedTemplate;
    private string? _cachedCountTemplate;
    private string? _cachedVariantLangToken;
    private string _variantRaiseLimitedLabel = string.Empty;
    private string? _cachedVariantHpTemplate;
    private string? _cachedVariantMsTemplate;
    private string? _cachedStatusEnabled;
    private string? _cachedStatusDisabled;
    private DutyActionSettings? _activeSettings;
    private bool _changed;

    public AutomationModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IMemApiData data,
        IMemApiAction? actions = null,
        IMemApiIcon? icons = null,
        IMemApiClient? client = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _data = data;
        _actions = actions;
        _icons = icons;
        _client = client;

        _occultHeaderCard = new Card { Id = "automation-occult-header", ContentsAction = DrawOccultHeaderContent };
        _variantHeaderCard = new Card { Id = "automation-variant-header", ContentsAction = DrawVariantHeaderContent };

        var phantomJobs = OccultCrescentCatalog.Jobs;
        _phantomJobStates = new PhantomJobUiState[phantomJobs.Length];
        _visiblePhantomIndices = new int[phantomJobs.Length];
        for (var i = 0; i < phantomJobs.Length; i++)
            _phantomJobStates[i] = new PhantomJobUiState(this, phantomJobs[i]);

        var variantActions = VariantActionCatalog.UiActions;
        _variantStates = new VariantActionUiState[variantActions.Length];
        for (var i = 0; i < variantActions.Length; i++)
            _variantStates[i] = new VariantActionUiState(this, variantActions[i]);
    }

    public ModuleInfo Info { get; } = new("automation", "module.automation", ModuleOrder.Automation); // 任务

    private int _activeTab;

    /// <summary>切换至指定页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, 1);

    public void DrawContent()
    {
        _changed = false;
        var settings = _configuration.DutyActions;
        _activeSettings = settings;

        PageScaffold.DrawHeader(App.Loc("module.automation"), App.Loc("automation.subtitle")); // 特殊玩法 / 副标题

        _tabLabels[0] = App.Loc("automation.occult_crescent"); // 蜃景幻界新月岛
        _tabLabels[1] = App.Loc("automation.variant_dungeon"); // 特殊迷宫探索

        SegmentedTabs.Draw("##automation-tabs", _tabLabels, ref _activeTab);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##automation-page", _activeTab);
        UiLayout.Spacer();

        if (_activeTab == 0)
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
        EnsureOccultLocalization();

        var currentRowId = DetectCurrentPhantomJobRowId();
        _activeCurrentRowId = currentRowId;
        if (currentRowId is { } detected && detected != _lastAutoExpandedJob)
        {
            _lastAutoExpandedJob = detected;
            for (var i = 0; i < _phantomJobStates.Length; i++)
            {
                if (_phantomJobStates[i].Job.RowId == detected)
                {
                    _phantomJobStates[i].Expanded = true;
                    break;
                }
            }
        }

        _occultHeaderCard.Draw();

        if (SettingSearch.Seeking && SettingSearch.CategoryKey is { } category)
        {
            foreach (var job in _phantomJobStates)
            {
                if (job.NameKey != category && !job.ActionKeys.Contains(category))
                    continue;
                job.Expanded = true;
                if (!JobMatchesQuery(job, _searchQuery.Trim()))
                    _searchQuery = string.Empty;
                break;
            }
        }

        EnsureVisiblePhantomJobs(currentRowId);

        ImTextureID? phantomJobAtlas = _icons is not null
            && _icons.TryGetGameTexture(PhantomJobIconAtlas, out var atlasWrap)
            && atlasWrap is not null
            ? atlasWrap.Handle
            : null;

        using (UiLayout.Disabled(!settings.AutoUseOccultCrescentActions))
        {
            for (var i = 0; i < _visiblePhantomCount; i++)
            {
                var state = _phantomJobStates[_visiblePhantomIndices[i]];
                DrawPhantomJobCard(state, settings, currentRowId == state.Job.RowId, phantomJobAtlas);
            }
        }

        if (_visiblePhantomCount == 0)
        {
            UiLayout.Spacer();
            UiText.Disabled(App.Loc("automation.no_matches")); // 没有匹配的辅助职业
        }
    }

    private void DrawOccultHeaderContent()
    {
        var settings = _activeSettings!;
        var autoUse = settings.AutoUseOccultCrescentActions;
        if (ConfigCheckbox.Draw(SettingSearch.Label("automation.occult_crescent.enabled"), ref autoUse)) // 自动使用辅助技能
        {
            settings.AutoUseOccultCrescentActions = autoUse;
            _changed = true;
        }

        UiLayout.SameLine();
        if (settings.AutoUseOccultCrescentActions)
            StatusBadge.Success(App.Loc("automation.status_enabled")); // 已启用
        else
            StatusBadge.Info(App.Loc("automation.status_disabled")); // 已关闭

        if (_activeCurrentRowId is { } activeRowId)
        {
            for (var i = 0; i < _phantomJobStates.Length; i++)
            {
                if (_phantomJobStates[i].Job.RowId == activeRowId)
                {
                    UiLayout.SameLine();
                    StatusBadge.Info(_phantomJobStates[i].EquippedBadge);
                    break;
                }
            }
        }

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("automation.occult_crescent.help")); // 新月岛帮助说明

        UiLayout.Divider();
        _ = UiSearchInput.Draw("##AutomationPhantomSearch", App.Loc("automation.search_hint"), ref _searchQuery, 64, logicalWidth: 260f); // 搜索辅助职业或技能名称
        UiLayout.SameLine();
        using (UiLayout.Disabled(!HasAnyExpandedPhantomJob()))
        {
            if (ScaledButton.Small(App.Loc("automation.collapse_all"))) // 全部折叠
            {
                for (var i = 0; i < _phantomJobStates.Length; i++)
                    _phantomJobStates[i].Expanded = false;
            }
        }
    }

    private void EnsureOccultLocalization()
    {
        var equippedTemplate = App.Loc("automation.phantom_job.summary_equipped"); // 当前装备 · {0}/{1}
        var countTemplate = App.Loc("automation.phantom_job.summary_count"); // {0}/{1}
        var badgeTemplate = App.Loc("automation.occult_crescent.equipped_badge"); // 当前装备：{0}
        if (string.Equals(_cachedOccultLangToken, badgeTemplate, StringComparison.Ordinal)
            && string.Equals(_cachedEquippedTemplate, equippedTemplate, StringComparison.Ordinal)
            && string.Equals(_cachedCountTemplate, countTemplate, StringComparison.Ordinal))
        {
            return;
        }

        _cachedOccultLangToken = badgeTemplate;
        _cachedEquippedTemplate = equippedTemplate;
        _cachedCountTemplate = countTemplate;
        _cachedSearchQuery = null;

        for (var i = 0; i < _phantomJobStates.Length; i++)
        {
            var state = _phantomJobStates[i];
            state.Name = App.Loc(state.NameKey); // 各辅助职业名称
            state.EquippedBadge = App.Loc("automation.occult_crescent.equipped_badge", state.Name); // 当前装备：{0}
            state.CachedEnabledCount = -1;
        }
    }

    private void EnsureVisiblePhantomJobs(uint? currentRowId)
    {
        if (string.Equals(_cachedSearchQuery, _searchQuery, StringComparison.Ordinal)
            && _cachedVisibleRowId == currentRowId)
        {
            return;
        }

        _cachedSearchQuery = _searchQuery;
        _cachedVisibleRowId = currentRowId;
        var query = _searchQuery.Trim();
        var count = 0;

        if (currentRowId is { } equippedId)
        {
            for (var i = 0; i < _phantomJobStates.Length; i++)
            {
                var state = _phantomJobStates[i];
                if (state.Job.RowId != equippedId || !JobMatchesQuery(state, query))
                    continue;
                _visiblePhantomIndices[count++] = i;
                break;
            }
        }

        for (var i = 0; i < _phantomJobStates.Length; i++)
        {
            var state = _phantomJobStates[i];
            if (currentRowId == state.Job.RowId || !JobMatchesQuery(state, query))
                continue;
            _visiblePhantomIndices[count++] = i;
        }

        _visiblePhantomCount = count;
    }

    private bool HasAnyExpandedPhantomJob()
    {
        for (var i = 0; i < _phantomJobStates.Length; i++)
        {
            if (_phantomJobStates[i].Expanded)
                return true;
        }
        return false;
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

    private void DrawPhantomJobCard(PhantomJobUiState state, DutyActionSettings settings, bool isCurrentEquipped, ImTextureID? phantomJobAtlas)
    {
        var job = state.Job;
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

        if (state.CachedEnabledCount != enabledCount || state.CachedEquipped != isCurrentEquipped)
        {
            state.CachedEnabledCount = enabledCount;
            state.CachedEquipped = isCurrentEquipped;
            state.Summary = isCurrentEquipped
                ? App.Loc("automation.phantom_job.summary_equipped", enabledCount, totalCount) // 当前装备 · {0}/{1}
                : App.Loc("automation.phantom_job.summary_count", enabledCount, totalCount);   // {0}/{1}
        }

        ImTextureID? iconTexture = null;
        Vector2? iconUv0 = null;
        Vector2? iconUv1 = null;
        if (phantomJobAtlas is { } atlas && TryComputePhantomJobUv(job.RowId, out var uv0, out var uv1))
        {
            iconTexture = atlas;
            iconUv0 = uv0;
            iconUv1 = uv1;
        }

        CollapsibleCard.Draw(
            state.CardId,
            state.Name,
            IslandGlyph.Bolt,
            iconColor,
            ref state.Expanded,
            state.DrawBody,
            state.Summary,
            iconTexture: iconTexture,
            iconUv0: iconUv0,
            iconUv1: iconUv1);
    }

    private void DrawPhantomJobBody(PhantomJobUiState state)
    {
        var settings = _activeSettings!;
        var job = state.Job;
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
                UiLayout.SameLine(0f, 6f * scale);
            }

            var name = _data.GetActionName(action.Id);
            var label = string.IsNullOrWhiteSpace(name) ? state.ActionFallbackLabels[i] : name;
            SettingSearch.Mark(state.ActionKeys[i]);
            var isActionEnabled = settings.IsActionEnabled(action.Id);
            if (ConfigCheckbox.Draw(label, ref isActionEnabled))
            {
                if (isActionEnabled)
                    settings.DisabledOccultCrescentActions.Remove(action.Id);
                else
                    settings.DisabledOccultCrescentActions.Add(action.Id);
                _changed = true;
            }

            if (action.Id is 41636 or 46598)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.followups")); // 需至少勾选一项后续技能才会自动释放；预言存在落空风险。
            else if (action.Id is 41606 or 41631 or 41633 or 41635)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.consumable")); // 自动使用会消耗对应的辅助道具。
            else if (action.Id == 41640)
                UiTooltip.ForLast(App.Loc("automation.occult_crescent.starfall")); // 陨石会消耗自身最大体力的 90%。

            if (action.TargetsDead)
            {
                using (UiLayout.Indent())
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.occult_crescent.raise_help")); // 受「共通技能 → 自动复活」开关与复活范围控制。
            }

            if (action.Options.Length > 0)
            {
                using (UiLayout.Indent())
                using (UiLayout.Disabled(!settings.IsActionEnabled(action.Id)))
                {
                    _changed |= DrawConditions(settings, action, state.ActionKeys[i], _client?.CurrentJob);
                }
            }
        }
    }

    // ════════════════════════════════════════════════════════════
    //  页签 1：特殊迷宫探索
    // ════════════════════════════════════════════════════════════

    private void DrawVariantTab(DutyActionSettings settings)
    {
        EnsureVariantLocalization();

        _variantHeaderCard.Draw();

        using (UiLayout.Disabled(!settings.AutoUseVariantActions))
        {
            for (var i = 0; i < _variantStates.Length; i++)
            {
                var state = _variantStates[i];
                var action = state.Action;
                if (SettingSearch.Seeking && (SettingSearch.IsTarget(state.ActionKey) || SettingSearch.CategoryKey == state.ActionKey))
                    state.Expanded = true;
                var name = _data.GetActionName(action.ActionId);
                var label = string.IsNullOrWhiteSpace(name) ? state.FallbackLabel : name;
                var enabled = settings.IsVariantActionEnabled(action.SettingsId);
                var (glyph, baseColor) = VariantVisuals(action.Kind);
                var iconColor = enabled ? baseColor : UiColors.StateStopped;
                var summary = GetVariantSummary(state, enabled, settings);
                ImTextureID? iconTexture = _icons is not null
                    && _icons.GetActionTexture(action.ActionId, out var wrap)
                    && wrap is not null
                    ? wrap.Handle
                    : null;

                CollapsibleCard.Draw(
                    state.CardId,
                    label,
                    glyph,
                    iconColor,
                    ref state.Expanded,
                    state.DrawBody,
                    summary,
                    iconTexture: iconTexture);
            }
        }
    }

    private void DrawVariantHeaderContent()
    {
        var settings = _activeSettings!;
        var autoUse = settings.AutoUseVariantActions;
        if (ConfigCheckbox.Draw(SettingSearch.Label("automation.variant_dungeon.enabled"), ref autoUse)) // 自动使用多变技能
        {
            settings.AutoUseVariantActions = autoUse;
            _changed = true;
        }

        UiLayout.SameLine();
        if (settings.AutoUseVariantActions)
            StatusBadge.Success(App.Loc("automation.status_enabled")); // 已启用
        else
            StatusBadge.Info(App.Loc("automation.status_disabled")); // 已关闭

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("automation.variant_dungeon.help")); // 在特殊迷宫探索中自动使用已勾选的多变技能（默认关闭）。
    }

    private void EnsureVariantLocalization()
    {
        var enableText = App.Loc("automation.variant_dungeon.enable_action"); // 启用
        var hpTemplate = App.Loc("automation.variant_dungeon.summary_hp"); // 已启用 · ≤{0}% HP
        var msTemplate = App.Loc("automation.variant_dungeon.summary_ms"); // 已启用 · <{0}ms
        var statusEnabled = App.Loc("automation.status_enabled"); // 已启用
        var statusDisabled = App.Loc("automation.status_disabled"); // 已关闭
        if (string.Equals(_cachedVariantLangToken, enableText, StringComparison.Ordinal)
            && string.Equals(_cachedVariantHpTemplate, hpTemplate, StringComparison.Ordinal)
            && string.Equals(_cachedVariantMsTemplate, msTemplate, StringComparison.Ordinal)
            && string.Equals(_cachedStatusEnabled, statusEnabled, StringComparison.Ordinal)
            && string.Equals(_cachedStatusDisabled, statusDisabled, StringComparison.Ordinal))
        {
            return;
        }

        _cachedVariantLangToken = enableText;
        _cachedVariantHpTemplate = hpTemplate;
        _cachedVariantMsTemplate = msTemplate;
        _cachedStatusEnabled = statusEnabled;
        _cachedStatusDisabled = statusDisabled;
        _variantRaiseLimitedLabel = $"{App.Loc("automation.variant_dungeon.raise_limited")}##variant-raise-limited"; // 允许使用限量复活 II（每场 1 次）

        for (var i = 0; i < _variantStates.Length; i++)
        {
            var state = _variantStates[i];
            state.EnableCheckboxLabel = $"{enableText}##variant-enable-{state.Action.ActionId}";
            state.CachedSummaryValue = int.MinValue;
        }
    }

    private void DrawVariantCardBody(VariantActionUiState state)
    {
        var settings = _activeSettings!;
        var action = state.Action;
        using var actionId = ImRaii.PushId((int)action.ActionId);
        var enabled = settings.IsVariantActionEnabled(action.SettingsId);
        SettingSearch.Mark(state.ActionKey);
        if (ConfigCheckbox.Draw(state.EnableCheckboxLabel, ref enabled))
        {
            if (enabled)
                settings.DisabledVariantActions.Remove(action.SettingsId);
            else
                settings.DisabledVariantActions.Add(action.SettingsId);
            _changed = true;
        }

        UiLayout.Divider();

        using (UiLayout.Indent())
        using (UiLayout.Disabled(!settings.IsVariantActionEnabled(action.SettingsId)))
        {
            _changed |= DrawVariantOptions(action, settings);
        }
    }

    private bool DrawVariantOptions(VariantActionInfo action, DutyActionSettings settings)
    {
        var changed = false;
        switch (action.Kind)
        {
            case VariantActionKind.Cure:
                var allowParty = settings.VariantCureAllowParty;
                if (ConfigCheckbox.Draw(SettingSearch.Label("automation.variant_dungeon.cure_party"), ref allowParty)) // 可治疗队友
                {
                    settings.VariantCureAllowParty = allowParty;
                    changed = true;
                }
                var cureHp = settings.EffectiveVariantCureHpPercent;
                if (DrawVariantSlider("automation.variant_dungeon.cure_threshold", ref cureHp, 1, 100)) // 目标生命不高于（%）时使用
                {
                    settings.VariantCureHpPercent = cureHp;
                    changed = true;
                }
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.cure_help")); // 多变治疗说明
                break;
            case VariantActionKind.Raise:
                var allowHardcast = settings.VariantRaiseAllowHardcast;
                if (ConfigCheckbox.Draw(SettingSearch.Label("automation.variant_dungeon.raise_hardcast"), ref allowHardcast)) // 允许硬读条复活
                {
                    settings.VariantRaiseAllowHardcast = allowHardcast;
                    changed = true;
                }
                var useSwiftcast = settings.VariantRaiseUseSwiftcast;
                if (ConfigCheckbox.Draw(SettingSearch.Label("automation.variant_dungeon.raise_swiftcast"), ref useSwiftcast)) // 使用即刻复活
                {
                    settings.VariantRaiseUseSwiftcast = useSwiftcast;
                    changed = true;
                }
                SettingSearch.Mark("automation.variant_dungeon.raise_limited");
                var useLimitedRaise = settings.VariantRaiseUseLimitedRaiseII;
                if (ConfigCheckbox.Draw(_variantRaiseLimitedLabel, ref useLimitedRaise))
                {
                    settings.VariantRaiseUseLimitedRaiseII = useLimitedRaise;
                    changed = true;
                }
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.raise_help")); // 多变复活说明
                break;
            case VariantActionKind.Rampart:
                var useOnAoe = settings.VariantRampartUseOnAoe;
                if (ConfigCheckbox.Draw(SettingSearch.Label("automation.variant_dungeon.rampart_aoe"), ref useOnAoe)) // 收到来袭 AOE / 死刑提示时使用
                {
                    settings.VariantRampartUseOnAoe = useOnAoe;
                    changed = true;
                }
                var rampartHp = settings.EffectiveVariantRampartHpPercent;
                if (DrawVariantSlider("automation.variant_dungeon.rampart_hp", ref rampartHp, 0, 100)) // 额外按自身生命使用（%）
                {
                    settings.VariantRampartHpPercent = rampartHp;
                    changed = true;
                }
                UiLayout.Spacer();
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(App.Loc("automation.variant_dungeon.rampart_help")); // 多变铁壁说明
                break;
            case VariantActionKind.SpiritDart:
                var dartRemaining = settings.EffectiveVariantSpiritDartRemainingMs;
                if (DrawVariantSlider("automation.variant_dungeon.spirit_dart_remaining", ref dartRemaining, 0, 10_000)) // 目标精神镖剩余低于（毫秒）
                {
                    settings.VariantSpiritDartRemainingMs = dartRemaining;
                    changed = true;
                }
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

    private string GetVariantSummary(VariantActionUiState state, bool enabled, DutyActionSettings settings)
    {
        if (!enabled)
            return _cachedStatusDisabled ?? App.Loc("automation.status_disabled"); // 已关闭

        var value = state.Action.Kind switch
        {
            VariantActionKind.Cure => settings.EffectiveVariantCureHpPercent,
            VariantActionKind.Rampart => settings.EffectiveVariantRampartHpPercent,
            VariantActionKind.SpiritDart => settings.EffectiveVariantSpiritDartRemainingMs,
            _ => 0,
        };

        if (state.CachedEnabled == enabled && state.CachedSummaryValue == value)
            return state.Summary;

        state.CachedEnabled = enabled;
        state.CachedSummaryValue = value;
        state.Summary = state.Action.Kind switch
        {
            VariantActionKind.Cure => App.Loc("automation.variant_dungeon.summary_hp", value), // 已启用 · ≤{0}% HP
            VariantActionKind.Rampart when value > 0 => App.Loc("automation.variant_dungeon.summary_hp", value), // 已启用 · ≤{0}% HP
            VariantActionKind.SpiritDart => App.Loc("automation.variant_dungeon.summary_ms", value), // 已启用 · <{0}ms
            _ => _cachedStatusEnabled ?? App.Loc("automation.status_enabled"), // 已启用
        };
        return state.Summary;
    }

    private static bool DrawVariantSlider(string labelKey, ref int value, int min, int max)
    {
        using (UiLayout.WithItemWidth(SliderWidth))
            return UiInput.SliderInt(SettingSearch.Label(labelKey), ref value, min, max);
    }

    private bool JobMatchesQuery(PhantomJobUiState state, string query)
    {
        if (query.Length == 0)
            return true;
        if (state.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var action in state.Job.Actions)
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

    private static bool DrawConditions(DutyActionSettings settings, PhantomAction action, string actionKey, JobId? currentJob)
    {
        var changed = false;
        var policy = action.Policy(settings);
        var all = settings.OccultCrescentConditions;
        foreach (var option in action.Options)
        {
            // 爆发对齐依赖职业的定时爆发增伤事实；没有事实的职业不展示该选项，避免勾选静默无效。
            if (option.Key == OwnBuffOnly && !BurstWindowFacts.TryGet(currentJob, out _))
                continue;
            var value = policy[option.Key];
            var key = OptionLabelKey(option.Key);
            if (SettingSearch.CategoryKey == actionKey && SettingSearch.Target is { } target && target.EndsWith(key, StringComparison.Ordinal))
                SettingSearch.Mark(target);
            if (!DrawOption(App.Loc(key), option, ref value))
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

    private static bool DrawOption(string label, PhantomOptionDefinition option, ref int value)
    {
        if (option.Min == 0 && option.Max == 1)
        {
            var enabled = value != 0;
            if (!ConfigCheckbox.Draw(label, ref enabled))
                return false;
            value = enabled ? 1 : 0;
            return true;
        }
        var current = value;
        bool updated;
        using (UiLayout.WithItemWidth(SliderWidth))
            updated = UiInput.SliderInt(label, ref current, option.Min, option.Max);
        value = current;
        return updated;
    }

    internal static string OptionLabelKey(PhantomActionOption option) => option switch
    {
        HpAtMost => "automation.phantom_options.hp_at_most", // HP 不高于（%）
        MpAtMost => "automation.phantom_options.mp_at_most", // MP 不高于（%）
        SelfOnly => "automation.phantom_options.self_only", // 只对自己施放
        OnlyInstant => "automation.phantom_options.only_instant", // 仅在瞬发时使用
        OnlyBoss => "automation.phantom_options.only_boss", // 只对首领使用
        OwnBuffOnly => "automation.phantom_options.own_buff_only", // 仅在自身增伤增益期间使用
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };

    private sealed class PhantomJobUiState
    {
        public readonly PhantomJob Job;
        public readonly string CardId;
        public readonly string NameKey;
        public readonly string[] ActionKeys;
        public readonly string[] ActionFallbackLabels;
        public readonly Action DrawBody;

        public string Name = string.Empty;
        public string EquippedBadge = string.Empty;
        public string Summary = string.Empty;
        public int CachedEnabledCount = -1;
        public bool CachedEquipped;
        public bool Expanded;

        public PhantomJobUiState(AutomationModule owner, PhantomJob job)
        {
            Job = job;
            CardId = $"##phantom-job-{job.RowId}";
            NameKey = $"automation.phantom_job.{job.RowId}";
            ActionKeys = new string[job.Actions.Length];
            ActionFallbackLabels = new string[job.Actions.Length];
            for (var i = 0; i < job.Actions.Length; i++)
            {
                ActionKeys[i] = ModuleSearchItems.ActionKey(job.Actions[i].Id);
                ActionFallbackLabels[i] = $"#{job.Actions[i].Id}";
            }
            DrawBody = () => owner.DrawPhantomJobBody(this);
        }
    }

    private sealed class VariantActionUiState
    {
        public readonly VariantActionInfo Action;
        public readonly string CardId;
        public readonly string ActionKey;
        public readonly string FallbackLabel;
        public readonly Action DrawBody;

        public string EnableCheckboxLabel = string.Empty;
        public string Summary = string.Empty;
        public bool CachedEnabled;
        public int CachedSummaryValue = int.MinValue;
        public bool Expanded;

        public VariantActionUiState(AutomationModule owner, VariantActionInfo action)
        {
            Action = action;
            CardId = $"##variant-{action.ActionId}";
            ActionKey = ModuleSearchItems.ActionKey(action.ActionId);
            FallbackLabel = $"#{action.ActionId}";
            DrawBody = () => owner.DrawVariantCardBody(this);
        }
    }
}
