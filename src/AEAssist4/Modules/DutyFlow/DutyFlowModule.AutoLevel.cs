using System.Globalization;
using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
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
    private const float AutoLevelRowBtnScale = 0.80f;

    private readonly Dictionary<(string SourceId, uint TerritoryId, string DutyKey, int RequiredIlvl), string> _candidateRowLabelCache = [];
    private Action _drawAutoLevelCandidatesList = null!;

    private int _cachedPlayerStatsLevel = -1;
    private int _cachedPlayerStatsIlvl = -1;
    private string _cachedPlayerStatsLang = string.Empty;
    private string _cachedPlayerStatsBadge = string.Empty;

    private string _cachedAutoLevelUpLabel = string.Empty;
    private string _cachedAutoLevelDownLabel = string.Empty;
    private string _cachedAutoLevelRemoveLabel = string.Empty;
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
    }

    private void InvalidateAutoLevelLabelCaches()
    {
        _candidateRowLabelCache.Clear();
    }

    private void EnsureAutoLevelLocalization(string lang)
    {
        _cachedPlayerStatsLang = string.Empty;
        _candidateRowLabelCache.Clear();
        _cachedAutoLevelUpLabel = App.Loc("dutyflow.auto_level_up"); // 上移
        _cachedAutoLevelDownLabel = App.Loc("dutyflow.auto_level_down"); // 下移
        _cachedAutoLevelRemoveLabel = App.Loc("dutyflow.auto_level_remove"); // 移除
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
    }

    private void DrawAutoLevelCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var enabled = settings.Enabled;
        var isPaused = _service.IsPaused;
        var locked = enabled && !isPaused;
        var accent = UiColors.Accent();
        var style = ImGui.GetStyle();
        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        EnsureDutySelectorLocalization(lang);

        _autoLevelRenderEvals = _service.EvaluateAutoLevelCandidates(
            runPlan,
            out _autoLevelRenderPlayerLevel,
            out _autoLevelRenderPlayerIlvl);

        // 标题行：标题 + 当前玩家等级/装等徽章 + 右侧清空按钮
        UiText.Label(App.Loc("dutyflow.auto_level_card")); // 自动升级候选列表
        UiLayout.SameLine();
        StatusBadge.Draw(
            GetCachedPlayerStatsBadge(_autoLevelRenderPlayerLevel, _autoLevelRenderPlayerIlvl, lang),
            UiColors.Info,
            id: "df-al-player-stats");

        var clearLabel = App.Loc("dutyflow.auto_level_clear"); // 清空
        var clearW = IslandButton.Measure(clearLabel, IslandButtonKind.Outline).X;
        if (ImGui.GetContentRegionAvail().X >= clearW + style.ItemSpacing.X)
        {
            UiLayout.SameLine();
            var rightAvail = ImGui.GetContentRegionAvail().X;
            if (rightAvail > clearW)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + rightAvail - clearW);
        }

        using (UiLayout.Disabled(locked))
        {
            if (IslandButton.Draw(
                    "##df-al-clear",
                    clearLabel,
                    IslandButtonKind.Outline,
                    UiColors.Error,
                    enabled: !locked && runPlan.AutoLevelCandidates.Count > 0))
            {
                runPlan.AutoLevelCandidates.Clear();
                _changed = true;
                _hasRefreshedPreview = false;
            }
        }

        UiLayout.Divider();

        using (UiLayout.Disabled(locked))
        {
            if (runPlan.SelectionMode != DutySelectionMode.AutoLevelCandidates)
            {
                if (IslandButton.Draw(
                        "##df-al-activate",
                        App.Loc("dutyflow.auto_level_activate"), // 切换为自动升级模式
                        IslandButtonKind.Primary,
                        accent))
                {
                    runPlan.SelectionMode = DutySelectionMode.AutoLevelCandidates;
                    _changed = true;
                    _hasRefreshedPreview = false;
                }

                UiLayout.Spacer();
            }

            var targetLevel = runPlan.AutoLevelTargetLevel;
            var targetLevelLabel = SettingSearch.Label("dutyflow.auto_level_target_level"); // 目标等级上限
            using (UiLayout.WithLabeledItemWidth(RunCountInputWidth, targetLevelLabel))
            {
                if (UiInput.DigitsInt(targetLevelLabel, ref targetLevel, 0, 100))
                {
                    runPlan.AutoLevelTargetLevel = targetLevel;
                    _changed = true;
                }
            }
            UiTooltip.ForLast(App.Loc("dutyflow.auto_level_target_level_hint")); // 设为 0 表示不限制；达到目标等级后停止自动排本。
        }

        UiLayout.Spacer();

        if (runPlan.AutoLevelCandidates.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("dutyflow.auto_level_empty")); // 暂未添加候选副本。点击上方副本行左侧「候选」可将任意来源的副本加入列表，系统会自动选择当前可进的最高等级副本。
            return;
        }

        UiLayout.Child(
            "##df-candidate-list",
            new Vector2(0f, AutoLevelListHeight * ImGuiHelpers.GlobalScale),
            _drawAutoLevelCandidatesList);
    }

    private void DrawAutoLevelCandidateListContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var locked = settings.Enabled && ! _service.IsPaused;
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
            }

            UiLayout.SameLine();
            var statusLabel = ResolveCandidateStatusLabel(in eval, out var statusColor);
            StatusBadge.Draw(statusLabel, statusColor, id: "df-al-status");
            if (ImGui.IsItemHovered())
                UiTooltip.ForLast(FormatCandidateStatusTooltip(in eval, _autoLevelRenderPlayerLevel, _autoLevelRenderPlayerIlvl, runPlan.AutoLevelTargetLevel, runPlan.EntryMode));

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
        }
        else if (moveUpIndex > 0 && moveUpIndex < runPlan.AutoLevelCandidates.Count)
        {
            (runPlan.AutoLevelCandidates[moveUpIndex - 1], runPlan.AutoLevelCandidates[moveUpIndex]) =
                (runPlan.AutoLevelCandidates[moveUpIndex], runPlan.AutoLevelCandidates[moveUpIndex - 1]);
            _changed = true;
            _hasRefreshedPreview = false;
        }
        else if (moveDownIndex >= 0 && moveDownIndex + 1 < runPlan.AutoLevelCandidates.Count)
        {
            (runPlan.AutoLevelCandidates[moveDownIndex], runPlan.AutoLevelCandidates[moveDownIndex + 1]) =
                (runPlan.AutoLevelCandidates[moveDownIndex + 1], runPlan.AutoLevelCandidates[moveDownIndex]);
            _changed = true;
            _hasRefreshedPreview = false;
        }

        UiLayout.Spacer();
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
