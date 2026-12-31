using System.Globalization;
using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    private const float AutoLevelListHeight = 190f;
    private const float AutoLevelPickerHeight = 200f;
    private const float AutoLevelRowBtnScale = 0.80f;

    private readonly Dictionary<(string SourceId, uint TerritoryId, string DutyKey, int RequiredIlvl), string> _candidateRowLabelCache = [];
    private Action _drawAutoLevelCandidatesList = null!;
    private Action _drawAutoLevelPoolContent = null!;
    private Action _drawAutoLevelPickerList = null!;

    private bool _autoLevelPoolExpanded;
    private bool _autoLevelPickerExpanded;

    private int _cachedPlayerStatsLevel = -1;
    private int _cachedPlayerStatsIlvl = -1;
    private string _cachedPlayerStatsLang = string.Empty;
    private string _cachedPlayerStatsBadge = string.Empty;

    private int _cachedPoolSummaryCount = -1;
    private string _cachedPoolSummaryLang = string.Empty;
    private string _cachedPoolSummaryText = string.Empty;

    private int _cachedGoalCurLevel = -1;
    private int _cachedGoalTargetLevel = -1;
    private string _cachedGoalLang = string.Empty;
    private string _cachedGoalText = string.Empty;

    private int _cachedAutoPreviewLevel = -1;
    private int _cachedAutoPreviewIlvl = -1;
    private int _cachedAutoPreviewTargetLevel = -1;
    private DutyEntryMode _cachedAutoPreviewEntryMode;
    private DutyFlowMovementMode _cachedAutoPreviewMoveMode;
    private int _cachedAutoPreviewCandidateCount = -1;
    private int _cachedAutoPreviewFlowsVersion = -1;
    private int _cachedAutoPreviewSourceVersion = -1;
    private string _cachedAutoPreviewLang = string.Empty;
    private string _cachedAutoPreviewText = string.Empty;
    private string? _cachedAutoPreviewSourceTooltip;
    private Vector4 _cachedAutoPreviewColor = UiColors.Info;
    private bool _cachedAutoPreviewNeedsSetPos;
    private bool _hasAutoPreviewCache;

    private string _cachedAutoLevelUpLabel = string.Empty;
    private string _cachedAutoLevelDownLabel = string.Empty;
    private string _cachedAutoLevelRemoveLabel = string.Empty;
    private string _cachedCapChipLabel = string.Empty;
    private string _cachedAddCatalogLabel = string.Empty;
    private string _cachedHideCatalogLabel = string.Empty;
    private string _cachedStatusSelected = string.Empty;
    private string _cachedStatusReady = string.Empty;
    private string _cachedStatusDisabled = string.Empty;
    private string _cachedStatusMissing = string.Empty;
    private string _cachedStatusLowLevel = string.Empty;
    private string _cachedStatusLowIlvl = string.Empty;
    private string _cachedStatusMode = string.Empty;
    private string _cachedStatusSetPos = string.Empty;
    private string _cachedStatusLocked = string.Empty;
    private string _cachedStatusTargetReached = string.Empty;

    private int _autoLevelRenderPlayerLevel;
    private int _autoLevelRenderPlayerIlvl;
    private IReadOnlyList<DutyFlowCandidateEvaluation> _autoLevelRenderEvals = [];

    private void InitializeAutoLevelCard()
    {
        _drawAutoLevelCandidatesList = DrawAutoLevelCandidateListContent;
        _drawAutoLevelPoolContent = DrawAutoLevelPoolCardContent;
        _drawAutoLevelPickerList = DrawAutoLevelPickerListContent;
        _drawLevelJobOptions = DrawLevelJobOptions;
    }

    private void InvalidateAutoLevelLabelCaches()
    {
        _candidateRowLabelCache.Clear();
        _hasAutoPreviewCache = false;
    }

    private void EnsureAutoLevelLocalization(string lang)
    {
        _cachedPlayerStatsLang = string.Empty;
        _cachedPoolSummaryLang = string.Empty;
        _cachedGoalLang = string.Empty;
        _cachedAutoPreviewLang = string.Empty;
        _hasAutoPreviewCache = false;
        _candidateRowLabelCache.Clear();
        _cachedAutoLevelUpLabel = App.Loc("dutyflow.auto_level_up"); // 上移
        _cachedAutoLevelDownLabel = App.Loc("dutyflow.auto_level_down"); // 下移
        _cachedAutoLevelRemoveLabel = App.Loc("dutyflow.auto_level_remove"); // 移除
        _cachedCapChipLabel = App.Loc("dutyflow.auto_level_cap_chip"); // 满级 100
        _cachedAddCatalogLabel = App.Loc("dutyflow.auto_level_add_from_catalog"); // 添加候选副本
        _cachedHideCatalogLabel = App.Loc("dutyflow.auto_level_hide_catalog"); // 收起副本列表
        _cachedStatusSelected = App.Loc("dutyflow.auto_level_status_selected"); // 当前匹配
        _cachedStatusReady = App.Loc("dutyflow.auto_level_status_ready"); // 可用
        _cachedStatusDisabled = App.Loc("dutyflow.auto_level_status_disabled"); // 已停用
        _cachedStatusMissing = App.Loc("dutyflow.auto_level_status_missing"); // 配置缺失
        _cachedStatusLowLevel = App.Loc("dutyflow.auto_level_status_low_level"); // 等级不足
        _cachedStatusLowIlvl = App.Loc("dutyflow.auto_level_status_low_ilvl"); // 装等不足
        _cachedStatusMode = App.Loc("dutyflow.auto_level_status_mode"); // 入口不符
        _cachedStatusSetPos = App.Loc("dutyflow.auto_level_status_setpos"); // 需 SetPos
        _cachedStatusLocked = App.Loc("dutyflow.auto_level_status_locked"); // 未解锁
        _cachedStatusTargetReached = App.Loc("dutyflow.auto_level_status_target_reached"); // 已达目标
    }

    internal static bool IsAutoLevelCandidate(DutyRunPlan plan, string? sourceId, uint territoryId, string? dutyKey)
        => FindAutoLevelCandidateIndex(plan, sourceId, territoryId, dutyKey) >= 0;

    internal static int FindAutoLevelCandidateIndex(DutyRunPlan plan, string? sourceId, uint territoryId, string? dutyKey)
    {
        var normalizedSource = string.IsNullOrWhiteSpace(sourceId) ? string.Empty : sourceId.Trim();
        var normalizedKey = string.IsNullOrWhiteSpace(dutyKey) ? string.Empty : dutyKey.Trim();
        var list = plan.AutoLevelCandidates;
        for (var i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c is null)
                continue;
            if (!string.Equals(c.SourceId, normalizedSource, StringComparison.OrdinalIgnoreCase))
                continue;
            if (territoryId != 0u)
            {
                if (c.TerritoryId == territoryId)
                    return i;
            }
            else if (normalizedKey.Length > 0 && string.Equals(c.DutyKey, normalizedKey, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void ToggleAutoLevelCandidate(DutyRunPlan plan, string? sourceId, DutyFlowDocument doc)
    {
        var normalizedSource = string.IsNullOrWhiteSpace(sourceId) ? string.Empty : sourceId.Trim();
        var existing = FindAutoLevelCandidateIndex(plan, normalizedSource, doc.TerritoryId, doc.DutyKey);
        if (existing >= 0)
        {
            plan.AutoLevelCandidates.RemoveAt(existing);
        }
        else
        {
            plan.AutoLevelCandidates.Add(new DutyFlowAutoLevelCandidate
            {
                SourceId = normalizedSource,
                TerritoryId = doc.TerritoryId,
                ContentFinderConditionId = doc.ContentFinderConditionId,
                DutyKey = doc.DutyKey ?? string.Empty,
                Enabled = true,
            });
        }

        _changed = true;
        _hasRefreshedPreview = false;
        _hasAutoPreviewCache = false;
    }

    private void DrawAutoLevelModeSection(DutyRunPlan runPlan, string lang, Vector4 accent)
    {
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("dutyflow.auto_level_mode_desc")); // 按当前等级与装等自动选择最高可用练级副本，持续运行至达到目标等级。

        UiLayout.Spacer();

        // 当前实时匹配预览行
        RefreshAutoLevelPreview(runPlan, lang);
        UiText.Disabled(App.Loc("dutyflow.auto_level_next_label")); // 当前匹配：
        UiLayout.SameLine();
        StatusBadge.Draw(_cachedAutoPreviewText, _cachedAutoPreviewColor, id: "df-al-next-match");
        if (!string.IsNullOrEmpty(_cachedAutoPreviewSourceTooltip))
            UiTooltip.ForLast(_cachedAutoPreviewSourceTooltip);

        UiLayout.Spacer();

        using var queueLock = UiLayout.Disabled(_configuration.DutyFlow.Enabled && runPlan.LevelJobQueueEnabled);
        // 目标等级输入 + 快捷档位胶囊（70 / 80 / 90 / 满级 100）
        var effectiveTarget = DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(runPlan.AutoLevelTargetLevel);
        var targetLevel = effectiveTarget;
        if (runPlan.LevelJobQueueEnabled)
            SettingSearch.Mark("dutyflow.auto_level_target_level"); // 目标等级
        var targetLevelLabel = runPlan.LevelJobQueueEnabled
            ? SettingSearch.Label("dutyflow.jobs.shared") // 统一目标等级
            : SettingSearch.Label("dutyflow.auto_level_target_level"); // 目标等级
        using (UiLayout.WithLabeledItemWidth(RunCountInputWidth, targetLevelLabel))
        {
            if (UiInput.DigitsInt(targetLevelLabel, ref targetLevel, 1, DutyRunPlan.DefaultMaxLevel))
            {
                runPlan.AutoLevelTargetLevel = targetLevel;
                _changed = true;
                _hasAutoPreviewCache = false;
                _hasRefreshedPreview = false;
            }
        }
        UiTooltip.ForLast(App.Loc("dutyflow.auto_level_target_level_hint")); // 达到此等级后停止自动排本（1–100，默认 100 满级）。

        DrawTargetLevelChip("##df-al-cap-70", "70", 70, runPlan, accent, firstChip: true);
        DrawTargetLevelChip("##df-al-cap-80", "80", 80, runPlan, accent, firstChip: false);
        DrawTargetLevelChip("##df-al-cap-90", "90", 90, runPlan, accent, firstChip: false);
        DrawTargetLevelChip("##df-al-cap-100", _cachedCapChipLabel, DutyRunPlan.DefaultMaxLevel, runPlan, accent, firstChip: false);
        DrawLevelJobQueue(runPlan, accent);
    }

    private void DrawTargetLevelChip(string id, string label, int level, DutyRunPlan runPlan, Vector4 accent, bool firstChip)
    {
        var effectiveTarget = DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(runPlan.AutoLevelTargetLevel);
        var isActive = effectiveTarget == level;
        var kind = isActive ? IslandButtonKind.Primary : IslandButtonKind.Bordered;
        var gap = firstChip ? UiColors.SpaceMd * ImGuiHelpers.GlobalScale : ImGui.GetStyle().ItemSpacing.X;
        var needed = IslandButton.Measure(label, kind).X + gap;
        var remainOnPrevLine = (ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X) - ImGui.GetItemRectMax().X;
        if (remainOnPrevLine >= needed)
            UiLayout.SameLine(0f, gap);

        if (IslandButton.Draw(id, label, kind, accent))
        {
            runPlan.AutoLevelTargetLevel = level;
            _changed = true;
            _hasAutoPreviewCache = false;
            _hasRefreshedPreview = false;
        }
    }

    private void DrawAutoLevelPoolCollapsibleCard(DutyRunPlan runPlan, string lang)
    {
        var accent = UiColors.Accent();
        var count = runPlan.AutoLevelCandidates.Count;
        var summary = GetCachedPoolSummaryText(count, lang);
        CollapsibleCard.Draw(
            "##df-auto-level-pool-card",
            App.Loc("dutyflow.auto_level_pool_toggle"), // 自定义候选池（可选）
            IslandGlyph.Route,
            count > 0 ? accent : UiColors.Info,
            ref _autoLevelPoolExpanded,
            _drawAutoLevelPoolContent,
            summary);
    }

    private void DrawAutoLevelPoolCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var locked = settings.Enabled && !_service.IsPaused;
        var accent = UiColors.Accent();
        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        EnsureDutySelectorLocalization(lang);

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("dutyflow.auto_level_pool_hint")); // 不添加时自动从全部可用练级副本中择优；添加后仅从候选池按等级与装等择优。

        UiLayout.Spacer();

        using (UiLayout.Disabled(locked))
        {
            var toggleLabel = _autoLevelPickerExpanded ? _cachedHideCatalogLabel : _cachedAddCatalogLabel;
            if (IslandButton.Draw("##df-al-toggle-picker", toggleLabel, IslandButtonKind.Bordered, accent))
                _autoLevelPickerExpanded = !_autoLevelPickerExpanded;

            UiLayout.SameLine();
            if (IslandButton.Draw(
                    "##df-al-clear",
                    App.Loc("dutyflow.auto_level_clear"), // 清空
                    IslandButtonKind.Outline,
                    UiColors.Error,
                    enabled: !locked && runPlan.AutoLevelCandidates.Count > 0))
            {
                runPlan.AutoLevelCandidates.Clear();
                _changed = true;
                _hasRefreshedPreview = false;
                _hasAutoPreviewCache = false;
            }

            if (_autoLevelPickerExpanded)
            {
                UiLayout.Spacer();
                DrawDutyBrowserFiltersAndList(runPlan, lang, AutoLevelPickerHeight, _drawAutoLevelPickerList);
            }
        }

        if (runPlan.AutoLevelCandidates.Count == 0)
            return;

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        _autoLevelRenderEvals = _service.EvaluateAutoLevelCandidates(
            runPlan,
            out _autoLevelRenderPlayerLevel,
            out _autoLevelRenderPlayerIlvl);

        UiLayout.Child(
            "##df-candidate-list",
            new Vector2(0f, AutoLevelListHeight * ImGuiHelpers.GlobalScale),
            _drawAutoLevelCandidatesList);
    }

    private void DrawAutoLevelPickerListContent()
    {
        const float CandBtnScale = 0.82f;
        var scale = ImGuiHelpers.GlobalScale;
        var pad = 8f * scale;
        UiLayout.Spacer();
        using var indent = UiLayout.Indent(pad);

        if (_service.IsPreviewFlowsLoading && _availableFlows.Count == 0 && _sourceGroups.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(_cachedLoadingLabel); // 正在加载副本流程…
            return;
        }

        var rows = _dutyCatalog.Rows;
        if (rows.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(_cachedEmptyLabel); // 没有符合筛选条件的副本
            return;
        }

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        var accent = UiColors.Accent();
        var style = ImGui.GetStyle();
        var btnSize = IslandButton.ComputeSize(
            UiFont.MeasureScaled(UiText.VisibleSpan(_cachedCandToggleLabel), ImGui.GetFontSize() * CandBtnScale),
            IslandButtonKind.Check,
            chevron: false,
            scale * CandBtnScale);
        var rowContentHeight = MathF.Max(ImGui.GetTextLineHeight() + style.FramePadding.Y * 2f, btnSize.Y);

        if (UiAutomationProbe.Enabled)
        {
            for (var i = 0; i < rows.Count; i++)
                DrawAutoLevelPickerRow(rows[i], plan, rowContentHeight, CandBtnScale, accent);
        }
        else
        {
            var rowHeight = rowContentHeight + style.ItemSpacing.Y;
            var clipper = ImGui.ImGuiListClipper();
            try
            {
                clipper.Begin(rows.Count, rowHeight);
                while (clipper.Step())
                {
                    for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                        DrawAutoLevelPickerRow(rows[i], plan, rowContentHeight, CandBtnScale, accent);
                }
            }
            finally
            {
                clipper.Destroy();
            }
        }

        UiLayout.Spacer();
    }

    private void DrawAutoLevelPickerRow(
        DutyFlowExpansionCatalog.SelectorRow row,
        DutyRunPlan plan,
        float rowContentHeight,
        float candBtnScale,
        Vector4 accent)
    {
        switch (row.Kind)
        {
            case DutyFlowExpansionCatalog.RowKind.Header:
                DrawDutyExpansionHeaderRow(row.Label, rowContentHeight);
                break;

            case DutyFlowExpansionCatalog.RowKind.Flow:
            {
                var doc = row.Flow;
                var inCandidates = doc is not null && IsAutoLevelCandidate(plan, row.SourceId, doc.TerritoryId, doc.DutyKey);
                if (IslandButton.Draw(
                        row.CandidateButtonId,
                        _cachedCandToggleLabel,
                        IslandButtonKind.Check,
                        accent,
                        isOn: inCandidates,
                        rowHeight: rowContentHeight,
                        contentScale: candBtnScale)
                    && doc is not null)
                {
                    ToggleAutoLevelCandidate(plan, row.SourceId, doc);
                }
                UiTooltip.ForLast(inCandidates ? _cachedCandRemoveHint : _cachedCandAddHint);

                UiLayout.SameLine();
                ImGui.AlignTextToFramePadding();
                if (UiSelect.Selectable(row.Label, inCandidates) && doc is not null)
                    ToggleAutoLevelCandidate(plan, row.SourceId, doc);
                break;
            }

            case DutyFlowExpansionCatalog.RowKind.DawnNoFlow:
                ImGui.Dummy(new Vector2(0f, rowContentHeight));
                UiLayout.SameLine(0f, 0f);
                ImGui.AlignTextToFramePadding();
                using (UiLayout.Disabled(true))
                    UiSelect.Selectable(row.Label, false);
                break;
        }
    }

    private void DrawAutoLevelCandidateListContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var locked = settings.Enabled && !_service.IsPaused;
        var accent = UiColors.Accent();
        var scale = ImGuiHelpers.GlobalScale;
        var pad = 6f * scale;
        var showSourceBadge = _sourceGroups.Count > 1;

        UiLayout.Spacer();
        using var indent = UiLayout.Indent(pad);

        var moveUpIndex = -1;
        var moveDownIndex = -1;
        var removeIndex = -1;
        var count = Math.Min(runPlan.AutoLevelCandidates.Count, _autoLevelRenderEvals.Count);

        for (var i = 0; i < count; i++)
        {
            var eval = _autoLevelRenderEvals[i];
            using var rowId = ImRaii.PushId(i);

            using (UiLayout.Disabled(locked))
            {
                if (IslandButton.Draw(
                        "##df-al-up",
                        _cachedAutoLevelUpLabel,
                        IslandButtonKind.Bordered,
                        accent,
                        enabled: !locked && i > 0,
                        contentScale: AutoLevelRowBtnScale))
                {
                    moveUpIndex = i;
                }

                UiLayout.SameLine();
                if (IslandButton.Draw(
                        "##df-al-down",
                        _cachedAutoLevelDownLabel,
                        IslandButtonKind.Bordered,
                        accent,
                        enabled: !locked && i + 1 < count,
                        contentScale: AutoLevelRowBtnScale))
                {
                    moveDownIndex = i;
                }

                UiLayout.SameLine();
                if (IslandButton.Icon(
                        "##df-al-rm",
                        IslandGlyph.Close,
                        filled: false,
                        _cachedAutoLevelRemoveLabel,
                        enabled: !locked,
                        sideLogical: 22f,
                        hoverColor: UiColors.Error))
                {
                    removeIndex = i;
                }
            }

            if (showSourceBadge)
            {
                UiLayout.SameLine();
                var isBuiltIn = string.IsNullOrWhiteSpace(eval.Spec.SourceId)
                    || string.Equals(eval.Spec.SourceId, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase);
                StatusBadge.Draw(
                    ResolveSourceDisplayNameById(eval.Spec.SourceId),
                    isBuiltIn ? UiColors.Info : accent,
                    id: "df-al-src");
                var srcTip = ResolveSourceTooltipById(eval.Spec.SourceId);
                if (!string.IsNullOrEmpty(srcTip))
                    UiTooltip.ForLast(srcTip);
            }

            UiLayout.SameLine();
            var statusLabel = ResolveCandidateStatusLabel(in eval, out var statusColor);
            StatusBadge.Draw(statusLabel, statusColor, id: "df-al-status");
            if (ImGui.IsItemHovered())
            {
                var effectiveTarget = _service.CurrentLevelTarget(runPlan);
                UiTooltip.ForLast(FormatCandidateStatusTooltip(in eval, _autoLevelRenderPlayerLevel, _autoLevelRenderPlayerIlvl, effectiveTarget, runPlan.EntryMode));
            }

            UiLayout.SameLine();
            ImGui.AlignTextToFramePadding();
            var rowLabel = GetCachedCandidateRowLabel(in eval);
            if (eval.IsSelected)
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.Success))
                    UiText.Label(rowLabel);
            }
            else if (!eval.IsEligible)
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Label(rowLabel);
            }
            else
            {
                UiText.Label(rowLabel);
            }
        }

        if (removeIndex >= 0 && removeIndex < runPlan.AutoLevelCandidates.Count)
        {
            runPlan.AutoLevelCandidates.RemoveAt(removeIndex);
            _changed = true;
            _hasRefreshedPreview = false;
            _hasAutoPreviewCache = false;
        }
        else if (moveUpIndex > 0 && moveUpIndex < runPlan.AutoLevelCandidates.Count)
        {
            (runPlan.AutoLevelCandidates[moveUpIndex - 1], runPlan.AutoLevelCandidates[moveUpIndex]) =
                (runPlan.AutoLevelCandidates[moveUpIndex], runPlan.AutoLevelCandidates[moveUpIndex - 1]);
            _changed = true;
            _hasRefreshedPreview = false;
            _hasAutoPreviewCache = false;
        }
        else if (moveDownIndex >= 0 && moveDownIndex + 1 < runPlan.AutoLevelCandidates.Count)
        {
            (runPlan.AutoLevelCandidates[moveDownIndex], runPlan.AutoLevelCandidates[moveDownIndex + 1]) =
                (runPlan.AutoLevelCandidates[moveDownIndex + 1], runPlan.AutoLevelCandidates[moveDownIndex]);
            _changed = true;
            _hasRefreshedPreview = false;
            _hasAutoPreviewCache = false;
        }

        UiLayout.Spacer();
    }

    private void RefreshAutoLevelPreview(DutyRunPlan runPlan, string lang)
    {
        _service.ReadLivePlayerStats(out var liveLevel, out var liveIlvl);
        var effectiveTarget = _service.CurrentLevelTarget(runPlan);
        var moveMode = _configuration.DutyFlow.MovementMode;
        if (_hasAutoPreviewCache
            && _cachedAutoPreviewLevel == liveLevel
            && _cachedAutoPreviewIlvl == liveIlvl
            && _cachedAutoPreviewTargetLevel == effectiveTarget
            && _cachedAutoPreviewEntryMode == runPlan.EntryMode
            && _cachedAutoPreviewMoveMode == moveMode
            && _cachedAutoPreviewCandidateCount == runPlan.AutoLevelCandidates.Count
            && _cachedAutoPreviewFlowsVersion == _availableFlowsVersion
            && _cachedAutoPreviewSourceVersion == _sourceGroupsVersion
            && string.Equals(_cachedAutoPreviewLang, lang, StringComparison.Ordinal))
        {
            return;
        }

        var matched = _service.PreviewAutoLevelNextMatch(
            runPlan,
            out liveLevel,
            out liveIlvl,
            out var matchedSourceId,
            out var reachedCap,
            out var needsSetPos);

        _cachedAutoPreviewLevel = liveLevel;
        _cachedAutoPreviewIlvl = liveIlvl;
        _cachedAutoPreviewTargetLevel = effectiveTarget;
        _cachedAutoPreviewEntryMode = runPlan.EntryMode;
        _cachedAutoPreviewMoveMode = moveMode;
        _cachedAutoPreviewCandidateCount = runPlan.AutoLevelCandidates.Count;
        _cachedAutoPreviewFlowsVersion = _availableFlowsVersion;
        _cachedAutoPreviewSourceVersion = _sourceGroupsVersion;
        _cachedAutoPreviewLang = lang;
        _cachedAutoPreviewNeedsSetPos = needsSetPos;
        _hasAutoPreviewCache = true;

        if (reachedCap)
        {
            _cachedAutoPreviewText = App.Loc("dutyflow.auto_level_reached_cap", effectiveTarget); // 已达目标 Lv.{0}
            _cachedAutoPreviewSourceTooltip = null;
            _cachedAutoPreviewColor = UiColors.Success;
            return;
        }

        if (matched is not null)
        {
            var flowName = _data.GetContentFinderConditionName(matched.ContentFinderConditionId)
                ?? _data.GetTerritoryDutyName(matched.TerritoryId)
                ?? (string.IsNullOrWhiteSpace(matched.DisplayName) ? matched.DutyKey : matched.DisplayName);
            _cachedAutoPreviewText = _sourceGroups.Count > 1 && !string.IsNullOrWhiteSpace(matchedSourceId)
                ? $"[Lv.{matched.MinLevel}] {flowName} · {ResolveSourceDisplayNameById(matchedSourceId)}"
                : $"[Lv.{matched.MinLevel}] {flowName}";
            _cachedAutoPreviewSourceTooltip = _sourceGroups.Count > 1 && !string.IsNullOrWhiteSpace(matchedSourceId)
                ? ResolveSourceTooltipById(matchedSourceId)
                : null;
            _cachedAutoPreviewColor = UiColors.Success;
            return;
        }

        _cachedAutoPreviewText = _service.IsPreviewFlowsLoading && _availableFlows.Count == 0
            ? _cachedLoadingLabel
            : App.Loc("dutyflow.auto_level_next_none"); // 暂无可进练级副本
        _cachedAutoPreviewSourceTooltip = null;
        _cachedAutoPreviewColor = needsSetPos ? UiColors.Warning : UiColors.TextMuted();
    }

    private string GetCachedPoolSummaryText(int count, string lang)
    {
        if (_cachedPoolSummaryCount == count && string.Equals(_cachedPoolSummaryLang, lang, StringComparison.Ordinal))
            return _cachedPoolSummaryText;

        _cachedPoolSummaryCount = count;
        _cachedPoolSummaryLang = lang;
        _cachedPoolSummaryText = count == 0
            ? App.Loc("dutyflow.auto_level_pool_summary_default") // 默认全自动匹配
            : App.Loc("dutyflow.auto_level_pool_summary_count", count); // 已选 {0} 项
        return _cachedPoolSummaryText;
    }

    private string GetCachedAutoLevelGoalMetric(int playerLevel, int targetLevel, string lang, out Vector4? color)
    {
        var effectiveTarget = DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(targetLevel);
        var reached = playerLevel > 0 && playerLevel >= effectiveTarget;
        color = reached ? UiColors.Success : null;

        if (_cachedGoalCurLevel == playerLevel
            && _cachedGoalTargetLevel == effectiveTarget
            && string.Equals(_cachedGoalLang, lang, StringComparison.Ordinal))
        {
            return _cachedGoalText;
        }

        _cachedGoalCurLevel = playerLevel;
        _cachedGoalTargetLevel = effectiveTarget;
        _cachedGoalLang = lang;
        if (reached)
            _cachedGoalText = App.Loc("dutyflow.auto_level_reached_cap", effectiveTarget); // 已达目标 Lv.{0}
        else if (playerLevel > 0)
            _cachedGoalText = string.Create(CultureInfo.InvariantCulture, $"Lv.{playerLevel} -> Lv.{effectiveTarget}");
        else
            _cachedGoalText = string.Create(CultureInfo.InvariantCulture, $"Lv.{effectiveTarget}");
        return _cachedGoalText;
    }

    private string GetCachedPlayerStatsBadge(int playerLevel, int playerIlvl, string lang)
    {
        if (_cachedPlayerStatsLevel == playerLevel
            && _cachedPlayerStatsIlvl == playerIlvl
            && string.Equals(_cachedPlayerStatsLang, lang, StringComparison.Ordinal))
        {
            return _cachedPlayerStatsBadge;
        }

        _cachedPlayerStatsLevel = playerLevel;
        _cachedPlayerStatsIlvl = playerIlvl;
        _cachedPlayerStatsLang = lang;
        if (playerLevel <= 0)
        {
            _cachedPlayerStatsBadge = App.Loc("dutyflow.auto_level_stats_unknown"); // 未获取等级
        }
        else if (playerIlvl > 0)
        {
            _cachedPlayerStatsBadge = string.Create(CultureInfo.InvariantCulture, $"Lv.{playerLevel} · iLvl {playerIlvl}");
        }
        else
        {
            _cachedPlayerStatsBadge = string.Create(CultureInfo.InvariantCulture, $"Lv.{playerLevel}");
        }

        return _cachedPlayerStatsBadge;
    }

    private string GetCachedCandidateRowLabel(in DutyFlowCandidateEvaluation eval)
    {
        var key = (eval.Spec.SourceId ?? string.Empty, eval.Spec.TerritoryId, eval.Spec.DutyKey ?? string.Empty, eval.RequiredItemLevel);
        if (_candidateRowLabelCache.TryGetValue(key, out var cached))
            return cached;

        var doc = eval.Document;
        var cfcId = eval.ResolvedConditionId != 0u ? eval.ResolvedConditionId : eval.Spec.ContentFinderConditionId;
        var name = _data.GetContentFinderConditionName(cfcId)
            ?? _data.GetTerritoryDutyName(eval.Spec.TerritoryId)
            ?? (doc is not null && !string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DisplayName : null)
            ?? (!string.IsNullOrWhiteSpace(eval.Spec.DutyKey) ? eval.Spec.DutyKey : $"Territory {eval.Spec.TerritoryId}");

        var minLevel = doc?.MinLevel ?? 0;
        var label = minLevel > 0
            ? (eval.RequiredItemLevel > 0
                ? string.Create(CultureInfo.InvariantCulture, $"[Lv.{minLevel} / iLvl {eval.RequiredItemLevel}] {name}")
                : string.Create(CultureInfo.InvariantCulture, $"[Lv.{minLevel}] {name}"))
            : name;

        _candidateRowLabelCache[key] = label;
        return label;
    }

    private string ResolveCandidateStatusLabel(in DutyFlowCandidateEvaluation eval, out Vector4 color)
    {
        if (eval.IsSelected)
        {
            color = UiColors.Success;
            return _cachedStatusSelected;
        }

        if (eval.IsEligible)
        {
            color = UiColors.Info;
            return _cachedStatusReady;
        }

        return eval.BlockReason switch
        {
            DutyFlowCandidateBlockReason.Disabled => AssignColor(UiColors.StateStopped, _cachedStatusDisabled, out color),
            DutyFlowCandidateBlockReason.FlowMissing => AssignColor(UiColors.Error, _cachedStatusMissing, out color),
            DutyFlowCandidateBlockReason.LevelTooLow => AssignColor(UiColors.Warning, _cachedStatusLowLevel, out color),
            DutyFlowCandidateBlockReason.ItemLevelTooLow => AssignColor(UiColors.Warning, _cachedStatusLowIlvl, out color),
            DutyFlowCandidateBlockReason.EntryModeUnsupported => AssignColor(UiColors.Warning, _cachedStatusMode, out color),
            DutyFlowCandidateBlockReason.DirectTeleportRequired => AssignColor(UiColors.Warning, _cachedStatusSetPos, out color),
            DutyFlowCandidateBlockReason.NotUnlocked => AssignColor(UiColors.Warning, _cachedStatusLocked, out color),
            DutyFlowCandidateBlockReason.TargetLevelReached => AssignColor(UiColors.Success, _cachedStatusTargetReached, out color),
            _ => AssignColor(UiColors.Warning, _cachedStatusMissing, out color),
        };
    }

    private static string AssignColor(Vector4 value, string text, out Vector4 color)
    {
        color = value;
        return text;
    }

    private string FormatCandidateStatusTooltip(
        in DutyFlowCandidateEvaluation eval,
        int playerLevel,
        int playerIlvl,
        int targetLevel,
        DutyEntryMode entryMode)
    {
        if (eval.IsSelected)
            return App.Loc("dutyflow.auto_level_reason_selected_hint"); // 当前等级与装等条件下优先级最高的可用副本。
        if (eval.IsEligible)
            return App.Loc("dutyflow.auto_level_reason_ready_hint"); // 满足全部入场条件，当前由更高等级或更靠前的副本优先执行。

        return eval.BlockReason switch
        {
            DutyFlowCandidateBlockReason.LevelTooLow => App.Loc("dutyflow.auto_level_reason_low_level_hint", playerLevel, eval.Document?.MinLevel ?? 0), // 当前等级 {0}，低于副本最低等级 {1}。
            DutyFlowCandidateBlockReason.ItemLevelTooLow => App.Loc("dutyflow.auto_level_reason_low_ilvl_hint", playerIlvl, eval.RequiredItemLevel), // 当前平均装等 {0}，低于副本需求装等 {1}。
            DutyFlowCandidateBlockReason.EntryModeUnsupported => App.Loc("dutyflow.auto_level_reason_mode_hint", EntryModeLabel(entryMode)), // 该副本不支持当前入口模式（{0}）。
            DutyFlowCandidateBlockReason.DirectTeleportRequired => App.Loc("dutyflow.auto_level_reason_setpos_hint"), // 该流程要求直接传送（SetPos）移动模式，请先在上方切换。
            DutyFlowCandidateBlockReason.NotUnlocked => App.Loc("dutyflow.auto_level_reason_locked_hint"), // 角色尚未解锁该副本。
            DutyFlowCandidateBlockReason.TargetLevelReached => App.Loc("dutyflow.auto_level_reason_target_reached_hint", playerLevel, targetLevel), // 当前等级 {0} 已达到目标等级上限 {1}。
            DutyFlowCandidateBlockReason.Disabled => App.Loc("dutyflow.auto_level_reason_disabled_hint"), // 该候选项当前已停用。
            _ => App.Loc("dutyflow.auto_level_reason_missing_hint"), // 未在对应来源中找到有效流程配置。
        };
    }
}
