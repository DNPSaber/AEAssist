using System.Globalization;
using AEAssist4.Config;
using AEAssist4.ContentPacks.UI;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Interface;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;

namespace AEAssist4.Mechanics;

/// <summary>机制避险设置页（分避险与引导、调试与诊断、配置仓库三页签）。</summary>
internal sealed class MechanicsModule : IModule
{
    public const int TabGeneral = 0;
    public const int TabDebug = 1;
    public const int TabRepositories = 2;

    private const int MaxDisplayedHazards = 16;
    private const float ClearanceSliderWidth = 220f;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly MechanicsCoordinator _coordinator;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MovementArbiter? _movementArbiter;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;
    private readonly ContentPacksPanel? _contentPacksPanel;

    private readonly string[] _tabLabels = new string[3];
    private readonly string[] _maturityLabels = new string[3];
    private readonly Card _coreCard;
    private readonly Card _visualsCard;
    private readonly OverlayVisibilitySelector _radarVisibility = new();
    private readonly Card _debugLayersCard;
    private readonly Card _debugDiagCard;
    private readonly Card _debugListsCard;

    private readonly RadarHazardItem[] _hazardBuffer = new RadarHazardItem[MaxDisplayedHazards];
    private readonly SlotDebugEntry[] _slotBuffer = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly UnplannedHitRecord[] _hitBuffer = new UnplannedHitRecord[MechanicsUnplannedHitTracker.RingCapacity];
    private bool _changed;
    private bool _isConflictBlocked;
    private string? _cachedConflictPluginName;
    private string? _cachedConflictLang;
    private string _cachedConflictBannerText = string.Empty;

    /// <summary>构造机制避险模块设置页。</summary>
    public MechanicsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        ILocalization localization,
        MechanicsCoordinator coordinator,
        EncounterHost encounterHost,
        MechanicsSolveDispatcher solveDispatcher,
        MovementArbiter? movementArbiter = null,
        MechanicsPluginConflictGuard? conflictGuard = null,
        ContentPacksPanel? contentPacksPanel = null,
        MechanicsIpcProvider? ipcProvider = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _coordinator = coordinator;
        _encounterHost = encounterHost;
        _solveDispatcher = solveDispatcher;
        _movementArbiter = movementArbiter;
        _conflictGuard = conflictGuard;
        _contentPacksPanel = contentPacksPanel;
        _ = ipcProvider;

        _coreCard = new Card { Id = "mechanics_core_card", ContentsAction = DrawCoreCardContent };
        _visualsCard = new Card { Id = "mechanics_radar_card", ContentsAction = DrawVisualsCardContent };
        _debugLayersCard = new Card { Id = "mechanics_debug_layers_card", ContentsAction = DrawDebugLayersCardContent };
        _debugDiagCard = new Card { Id = "mechanics_debug_card", ContentsAction = DrawDebugDiagnosticsCardContent };
        _debugListsCard = new Card { Id = "mechanics_debug_lists_card", ContentsAction = DrawDebugListsCardContent };
    }

    /// <inheritdoc />
    public ModuleInfo Info { get; } = new("mechanics", "module.mechanics", ModuleOrder.Mechanics); // 机制避险

    private int _activeTab;

    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, _tabLabels.Length - 1);

    /// <inheritdoc />
    public void DrawContent()
    {
        _changed = false;
        _isConflictBlocked = _conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true;
        if (_isConflictBlocked)
            _coordinator.DeactivateIfConflictBlocked();

        PageScaffold.DrawHeader(_localization.Translate("module.mechanics"), _localization.Translate("mechanics.subtitle")); // 机制避险 / 实时几何避险求解、2D 战术雷达与 3D 场景安全引导。

        if (_isConflictBlocked)
            UiBanner.Error(ResolveConflictBlockedBannerText()); // 检测到冲突插件 {0}，机制避险已自动关闭且禁止开启。请先停用该插件后再开启。
        else
            UiBanner.Warning(_localization.Translate("mechanics.conflict_warning_tip")); // 请勿与 BossModReborn、BossMod 等同类避险插件同时开启；检测到此类插件启用时，本模块会自动关闭并禁止开启。
        UiLayout.Spacer();

        _tabLabels[0] = _localization.Translate("mechanics.tab_general"); // 避险与引导
        _tabLabels[1] = _localization.Translate("mechanics.tab_debug"); // 调试与诊断
        _tabLabels[2] = _localization.Translate("mechanics.tab_repositories"); // 配置仓库

        SegmentedTabs.Draw("##mechanics-tabs", _tabLabels, ref _activeTab);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##mechanics-page", _activeTab);
        UiLayout.Spacer();

        if (_activeTab == TabGeneral)
        {
            _coreCard.Draw();
            _visualsCard.Draw();
        }
        else if (_activeTab == TabDebug)
        {
            _debugLayersCard.Draw();
            _debugDiagCard.Draw();
            _debugListsCard.Draw();
        }
        else
        {
            _contentPacksPanel?.DrawContent();
        }

        if (_changed)
        {
            var settings = _configuration.Mechanics;
            settings.Normalize();
            _coordinator.InvalidateEpoch();
            _configuration.Save(_pluginInterface);
        }
    }

    /// <inheritdoc />
    public void OnSelected() { }

    /// <inheritdoc />
    public void OnDeselected() { }

    // ── 页签 0：避险与引导 ──

    private void DrawCoreCardContent()
    {
        var settings = _configuration.Mechanics;
        var effectiveActive = !_isConflictBlocked && settings.ComputeIsEffectivelyActive();
        var isTakeover = !_isConflictBlocked && settings.Enabled && settings.ControlMovement;

        UiText.Label(_localization.Translate("mechanics.core_card")); // 避险求解器
        UiLayout.SameLine();
        if (_isConflictBlocked)
            StatusBadge.Error(_localization.Translate("mechanics.badge_conflict")); // 插件冲突
        else if (!effectiveActive)
            StatusBadge.Draw(_localization.Translate("mechanics.badge_idle"), UiColors.StateStopped); // 休眠
        else if (isTakeover)
            StatusBadge.Success(_localization.Translate("mechanics.badge_takeover")); // 强制接管
        else
            StatusBadge.Info(_localization.Translate("mechanics.badge_assist")); // 纯视觉辅助
        UiLayout.Divider();

        var enabled = !_isConflictBlocked && settings.Enabled;
        using (UiLayout.Disabled(_isConflictBlocked))
        {
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.enabled"), ref enabled) && !_isConflictBlocked) // 启用机制避险
            {
                settings.Enabled = enabled;
                _changed = true;
            }
        }
        UiTooltip.ForLast(_localization.Translate("mechanics.enabled_hint")); // 开启机制解析与求解器；未开启且关闭 2D 雷达时零后台占用。

        var modeDescKey = _isConflictBlocked
            ? "mechanics.mode_conflict_desc" // 检测到同类避险插件运行，本模块已自动关闭且不再运行；停用冲突插件后可重新开启。
            : !effectiveActive
                ? "mechanics.mode_idle_desc" // 当前未启用任何求解或显示项，零后台线程、零读盘占用。
                : (isTakeover
                    ? "mechanics.mode_takeover_desc" // 检测到危险或强制朝向机制时自动接管走位，手动移动随时优先。
                    : "mechanics.mode_assist_desc"); // 仅实时计算安全点并绘制 2D/3D 引导，不接管角色移动。
        using (UiColors.Push(ImGuiCol.Text, _isConflictBlocked ? UiColors.Warning : UiColors.TextMuted()))
            UiText.Wrapped(_localization.Translate(modeDescKey));

        // 紧凑状态指标带（宽度不足时自动换行）
        UiLayout.Spacer();
        var scale = ImGuiHelpers.GlobalScale;
        var metricGap = UiColors.SpaceLg * scale;
        var activeDuty = _encounterHost.ActiveDutyKey ?? "-";
        var hazardCount = _coordinator.LastHazardCount;
        var threadRunning = _solveDispatcher.IsAsyncThreadRunning;

        MetricGrid.MetricRow(_localization.Translate("mechanics.metric_duty"), activeDuty); // 当前副本：

        var hazardLabel = _localization.Translate("mechanics.metric_hazards"); // 活跃危险：
        var hazardVal = hazardCount.ToString(CultureInfo.InvariantCulture);
        if (CanPlaceNextMetricOnSameLine(hazardLabel, hazardVal, metricGap))
            UiLayout.SameLine(0f, metricGap);
        MetricGrid.MetricRow(hazardLabel, hazardVal, hazardCount > 0 ? UiColors.Warning : null);

        var asyncLabel = _localization.Translate("mechanics.metric_async"); // 求解线程：
        var asyncVal = _localization.Translate(threadRunning ? "mechanics.thread_running" : "mechanics.thread_idle"); // 运行中 / 休眠
        if (CanPlaceNextMetricOnSameLine(asyncLabel, asyncVal, metricGap))
            UiLayout.SameLine(0f, metricGap);
        MetricGrid.MetricRow(asyncLabel, asyncVal, threadRunning ? UiColors.Success : UiColors.TextMuted());

        UiLayout.Divider();

        using (UiLayout.Disabled(_isConflictBlocked))
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.section_actions")); // 行动与交互

            var controlMovement = settings.ControlMovement;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.control_movement"), ref controlMovement)) // 允许控制移动
            {
                settings.ControlMovement = controlMovement;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.control_movement_hint")); // 允许在危险或强制朝向机制时自动接管角色移动；关闭时退回纯视觉辅助。

            var autoSprint = settings.AutoSprintEnabled;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.auto_sprint"), ref autoSprint)) // 危险窗口自动冲刺
            {
                settings.AutoSprintEnabled = autoSprint;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.auto_sprint_hint")); // 检测到常规移速来不及离开危险区时自动触发冲刺。

            var autoApproach = settings.AutoApproachTargetInCombat;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.auto_approach_target"), ref autoApproach)) // 超出射程自动贴近
            {
                settings.AutoApproachTargetInCombat = autoApproach;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.auto_approach_target_hint")); // 战斗中无危险且超出攻击距离时自动走入目标攻击圈（读条、静止与背对期间跳过）。

            var enableChoreography = settings.EnableTimelineChoreography;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.enable_timeline_choreography"), ref enableChoreography)) // 按时间轴攻略提前站位
            {
                settings.EnableTimelineChoreography = enableChoreography;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.enable_timeline_choreography_hint")); // 高难副本中结合阶段时间轴与所选攻略，利用瞬发与滑步窗口提前移向机制点位。

            var autoInteract = settings.AutoInteractInCombat;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.auto_interact_in_combat"), ref autoInteract)) // 战斗中自动交互机制物件
            {
                settings.AutoInteractInCombat = autoInteract;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.auto_interact_in_combat_hint")); // 靠近副本机制机关或气泡时自动发起交互，并保留原战斗目标。

            var autoDutyActions = settings.AutoUseMechanicDutyActions;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.auto_use_mechanic_duty_actions"), ref autoDutyActions)) // 自动使用机制副本特殊技能
            {
                settings.AutoUseMechanicDutyActions = autoDutyActions;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.auto_use_mechanic_duty_actions_hint")); // 躲避地震或浮空等机制需要时自动触发副本特殊技能，避免延迟连按重复开关。

            UiLayout.Divider();

            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.section_overworld")); // 野外遭遇

            var enableOverworld = settings.EnableOverworldEncounters;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.enable_overworld"), ref enableOverworld)) // 启用野外遭遇机制脚本
            {
                settings.EnableOverworldEncounters = enableOverworld;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.enable_overworld_hint")); // 在 FATE 首领、任务单人战与金碟 GATE 中按敌对目标 DataId 自动激活野外机制脚本。

            var preferBuiltInHunts = settings.PreferBuiltInHunts;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.prefer_built_in_hunts"), ref preferBuiltInHunts)) // 狩猎优先使用内置模块
            {
                settings.PreferBuiltInHunts = preferBuiltInHunts;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.prefer_built_in_hunts_hint")); // 默认启用内置恶名精英狩猎模块，避免与野外脚本重复触发。

            _maturityLabels[0] = _localization.Translate("mechanics.overworld_maturity_verified"); // 仅已验证
            _maturityLabels[1] = _localization.Translate("mechanics.overworld_maturity_contributed"); // 含社区贡献
            _maturityLabels[2] = _localization.Translate("mechanics.overworld_maturity_wip"); // 含开发中（WIP）
            var maturityIndex = Math.Clamp((int)settings.OverworldMaturity, 0, _maturityLabels.Length - 1);
            var maturityLabel = SettingSearch.Label("mechanics.overworld_maturity"); // 野外脚本成熟度
            using (UiLayout.WithLabeledItemWidth(ClearanceSliderWidth, maturityLabel))
            {
                UiSelect.Combo(maturityLabel, _maturityLabels[maturityIndex], () =>
                {
                    for (var i = 0; i < _maturityLabels.Length; i++)
                    {
                        if (UiSelect.Selectable(_maturityLabels[i], i == maturityIndex))
                        {
                            settings.OverworldMaturity = (OverworldMaturityPolicy)i;
                            _changed = true;
                        }
                    }
                });
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.overworld_maturity_hint")); // 控制可激活的野外脚本成熟度上限；已移除历史条目永远不会激活。

            UiLayout.Divider();

            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.section_solver")); // 求解参数

            var extraClearance = settings.Coop.ExtraSafetyClearanceYalms;
            var extraClearanceLabel = SettingSearch.Label("mechanics.extra_safety_clearance"); // 危险边缘额外距离
            using (UiLayout.WithLabeledItemWidth(ClearanceSliderWidth, extraClearanceLabel))
            {
                if (UiInput.SliderFloat(extraClearanceLabel, ref extraClearance, 0f, 3.0f, "%.1f y"))
                {
                    settings.Coop.ExtraSafetyClearanceYalms = MathF.Round(extraClearance * 10f) * 0.1f;
                    _changed = true;
                }
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.extra_safety_clearance_hint")); // 躲避时在危险区边缘外额外留出的距离（米），空间紧张时自动缩小距离（0 最小边距）。

            var asyncEnabled = settings.AsyncSolverEnabled;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.async_solver"), ref asyncEnabled)) // 启用后台异步求解
            {
                settings.AsyncSolverEnabled = asyncEnabled;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.async_solver_hint")); // 在独立后台线程异步求解复杂机制，降低游戏主线程帧耗。
        }
    }

    private void DrawVisualsCardContent()
    {
        var settings = _configuration.Mechanics;

        UiText.Label(_localization.Translate("mechanics.radar_card")); // 视觉引导
        if (!_isConflictBlocked && settings.Radar.Enabled)
        {
            UiLayout.SameLine();
            StatusBadge.Success(_localization.Translate("mechanics.badge_radar_on")); // 2D 雷达开
        }
        if (!_isConflictBlocked && settings.Enabled && settings.Radar.ShowWorld3DOverlay)
        {
            UiLayout.SameLine();
            StatusBadge.Info(_localization.Translate("mechanics.badge_scene_on")); // 3D 引导开
        }
        UiLayout.Divider();

        using (UiLayout.Disabled(_isConflictBlocked))
        {
            // 2D 战术雷达
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.section_radar_2d")); // 2D 战术雷达

            var radarEnabled = !_isConflictBlocked && settings.Radar.Enabled;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.radar_enabled"), ref radarEnabled) && !_isConflictBlocked) // 显示 2D 战术雷达
            {
                settings.Radar.Enabled = radarEnabled;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.radar_enabled_hint")); // 打开独立的 2D 战术雷达窗口，可单独开启作纯视觉参考。

            using (UiLayout.Indent())
            {
                var cameraUp = settings.Radar.Orientation == RadarOrientationMode.CameraUp;
                var cameraLabel = _localization.Translate("mechanics.radar_camera_up"); // 镜头朝上
                if (ConfigCheckbox.Draw(cameraLabel, ref cameraUp))
                {
                    settings.Radar.Orientation = cameraUp ? RadarOrientationMode.CameraUp : RadarOrientationMode.NorthUp;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_camera_up");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_camera_up_hint")); // 雷达随游戏镜头朝向旋转（前方朝上）；关闭时固定正北朝上。

                var bossRingsLabel = _localization.Translate("mechanics.radar_show_boss_hitbox_rings"); // 显示首领判定圈
                if (CanPlaceNextCheckboxOnSameLine(bossRingsLabel))
                    UiLayout.SameLine();
                var showBossRings = settings.Radar.ShowBossHitboxRings;
                if (ConfigCheckbox.Draw(bossRingsLabel, ref showBossRings))
                {
                    settings.Radar.ShowBossHitboxRings = showBossRings;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_show_boss_hitbox_rings");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_show_boss_hitbox_rings_hint")); // 在 2D 战术雷达上显示首领与精英目标的判定范围圈。

                var radar = settings.Radar;
                radar.ShowBossPositionals = RadarOption("mechanics.radar_positionals", "mechanics.radar_positionals_hint", radar.ShowBossPositionals);
                radar.ShowPartyRoles = RadarOption("mechanics.radar_roles", "mechanics.radar_roles_hint", radar.ShowPartyRoles, true);
                radar.ShowMechanicArrows = RadarOption("mechanics.radar_arrows", "mechanics.radar_arrows_hint", radar.ShowMechanicArrows, true);
                var waymarksLabel = _localization.Translate("mechanics.radar_show_field_waymarks"); // 显示场地标点
                if (CanPlaceNextCheckboxOnSameLine(waymarksLabel))
                    UiLayout.SameLine();
                var showWaymarks = settings.Radar.ShowFieldWaymarks;
                if (ConfigCheckbox.Draw(waymarksLabel, ref showWaymarks))
                {
                    settings.Radar.ShowFieldWaymarks = showWaymarks;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_show_field_waymarks");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_show_field_waymarks_hint")); // 在雷达上显示已放置的标点。圆形为 A–D，方形为 1–4。

                var lockPositionLabel = _localization.Translate("mechanics.radar_lock_position"); // 锁定位置
                if (CanPlaceNextCheckboxOnSameLine(lockPositionLabel))
                    UiLayout.SameLine();
                var lockPosition = settings.Radar.LockPosition;
                if (ConfigCheckbox.Draw(lockPositionLabel, ref lockPosition))
                {
                    settings.Radar.LockPosition = lockPosition;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_lock_position");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_lock_position_hint")); // 固定雷达位置并穿透画布以便拖拽视角，右上角自动移动开关仍可点击（HUD 布局编辑模式下临时解锁）。

                var transparentLabel = _localization.Translate("mechanics.radar_transparent_background"); // 背景透明
                if (CanPlaceNextCheckboxOnSameLine(transparentLabel))
                    UiLayout.SameLine();
                var transparentBg = settings.Radar.TransparentBackground;
                if (ConfigCheckbox.Draw(transparentLabel, ref transparentBg))
                {
                    settings.Radar.TransparentBackground = transparentBg;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_transparent_background");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_transparent_background_hint")); // 隐藏雷达窗口底色与外框，仅保留透明标题、场地轮廓、危险区与标记（未锁定时仍可拖动位置）。

                var dangerHighlightLabel = _localization.Translate("mechanics.radar_danger_highlight"); // 危险高亮提示
                if (CanPlaceNextCheckboxOnSameLine(dangerHighlightLabel))
                    UiLayout.SameLine();
                var showDangerHighlight = settings.Radar.ShowDangerHighlight;
                if (ConfigCheckbox.Draw(dangerHighlightLabel, ref showDangerHighlight))
                {
                    settings.Radar.ShowDangerHighlight = showDangerHighlight;
                    _changed = true;
                }
                SettingSearch.MarkLastItem("mechanics.radar_danger_highlight");
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_danger_highlight_hint")); // 角色身处危险区、或即将因机制处理失误受到高伤害时，雷达外框变为红色高亮（透明背景模式下高亮雷达画布边缘）。

                var zoomPercent = RadarUiSettings.NormalizeZoomScale(settings.Radar.ZoomScale) * 100f;
                var zoomLabel = SettingSearch.Label("mechanics.radar_zoom_scale"); // 雷达缩放
                using (UiLayout.WithLabeledItemWidth(ClearanceSliderWidth, zoomLabel))
                {
                    if (UiInput.SliderFloat(
                            zoomLabel,
                            ref zoomPercent,
                            RadarUiSettings.MinZoomScale * 100f,
                            RadarUiSettings.MaxZoomScale * 100f,
                            "%.0f%%"))
                    {
                        settings.Radar.ZoomScale = RadarUiSettings.NormalizeZoomScale(MathF.Round(zoomPercent) / 100f);
                    }
                    if (ImGui.IsItemDeactivatedAfterEdit())
                    {
                        settings.Radar.Normalize();
                        _configuration.Save(_pluginInterface);
                    }
                }
                UiTooltip.ForLast(_localization.Translate("mechanics.radar_zoom_scale_hint")); // 按比例调整战术雷达正方形窗口与场地的显示大小（50%–300%）。

                var visibilityChanged = false;
                settings.Radar.Visibility = _radarVisibility.Draw("mechanics.radar_visibility", settings.Radar.Visibility, ref visibilityChanged);
                if (visibilityChanged)
                    _configuration.Save(_pluginInterface);
            }

            UiLayout.Divider();

            // 3D 场景与穿越引导
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.section_scene_3d")); // 3D 场景与穿越引导

            var sceneEnabled = settings.Radar.ShowWorld3DOverlay;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.scene_guide_enabled"), ref sceneEnabled)) // 显示 3D 场景辅助线
            {
                settings.Radar.ShowWorld3DOverlay = sceneEnabled;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.scene_guide_enabled_hint")); // 在 3D 场景中绘制安全点引导路径、后续预告虚线与击退落点提示。

            using (UiLayout.Indent())
            using (UiLayout.Disabled(!settings.Radar.ShowWorld3DOverlay))
            {
                var showFuture = settings.Radar.ShowFuturePathSegments;
                if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.scene_guide_future_segments"), ref showFuture)) // 预告后续多段虚线路径
                {
                    settings.Radar.ShowFuturePathSegments = showFuture;
                    _changed = true;
                }
                UiTooltip.ForLast(_localization.Translate("mechanics.scene_guide_future_segments_hint")); // 提前以虚线标出下一阶段的连段走位路径与次级安全点。

                var showKbChevrons = settings.Radar.ShowKnockbackChevrons;
                if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.scene_guide_knockback_chevrons"), ref showKbChevrons)) // 显示 3D 击退落点箭头
                {
                    settings.Radar.ShowKnockbackChevrons = showKbChevrons;
                    _changed = true;
                }
                UiTooltip.ForLast(_localization.Translate("mechanics.scene_guide_knockback_chevrons_hint")); // 未覆盖防击退或遭遇无法免疫的击退时，标出实时位移方向与落点安全状态。
            }

            var showTraversalGuides = settings.Radar.ShowTraversalGuides;
            if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.show_traversal_guides"), ref showTraversalGuides)) // 显示立体穿越与交互引导
            {
                settings.Radar.ShowTraversalGuides = showTraversalGuides;
                _changed = true;
            }
            UiTooltip.ForLast(_localization.Translate("mechanics.show_traversal_guides_hint")); // 在 3D 场景与 2D 雷达上显示弹跳垫弧线、传送门、交互与特殊技能提示。
        }
    }

    // ── 页签 1：调试与诊断 ──

    private void DrawDebugLayersCardContent()
    {
        var settings = _configuration.Mechanics;

        UiText.Label(_localization.Translate("mechanics.debug_layers_card")); // 调试图层
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(_localization.Translate("mechanics.debug_layers_hint")); // 在 2D 雷达与 3D 场景中叠加求解器内部几何信息，仅排障时开启。
        UiLayout.Spacer();

        var showSippPath = settings.Debug.ShowSippPath;
        if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.debug_sipp_path"), ref showSippPath)) // SIPP 路径点与等待点
        {
            settings.Debug.ShowSippPath = showSippPath;
            _changed = true;
        }

        var showHazardLabels = settings.Debug.ShowHazardLabels;
        if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.debug_hazard_labels"), ref showHazardLabels)) // 危险 ID 与剩余倒计时
        {
            settings.Debug.ShowHazardLabels = showHazardLabels;
            _changed = true;
        }

        var showSlotAnchors = settings.Debug.ShowSlotAnchors;
        if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.debug_slot_anchors"), ref showSlotAnchors)) // 组合槽位锚点与绑定线
        {
            settings.Debug.ShowSlotAnchors = showSlotAnchors;
            _changed = true;
        }

        var showCorridor = settings.Debug.ShowCorridorCells;
        if (ConfigCheckbox.Draw(SettingSearch.Label("mechanics.debug_corridor_cells"), ref showCorridor)) // 走廊粗格中心点
        {
            settings.Debug.ShowCorridorCells = showCorridor;
            _changed = true;
        }
    }

    private void DrawDebugDiagnosticsCardContent()
    {
        var enc = _coordinator.GetEncounterDebugInfo();
        var stats = _coordinator.GetSolveStats();
        var res = stats.LastResult;

        UiText.Label(_localization.Translate("mechanics.debug.card")); // 调试诊断详情
        UiLayout.SameLine();
        StatusBadge.Info(_solveDispatcher.LastSolveMode.ToString());
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(_localization.Translate("mechanics.debug_section_engine")); // 副本与引擎

        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_engine"), // 副本引擎：
            string.Create(
                CultureInfo.InvariantCulture,
                $"T={enc.TerritoryId} | duty={(string.IsNullOrEmpty(enc.DutyKey) ? "-" : enc.DutyKey)} | stage={(string.IsNullOrEmpty(enc.ActiveStageId) ? "-" : enc.ActiveStageId)} | rules={enc.DeclarativeRuleCount} | effects={enc.ActiveEffectCount} | strat={(string.IsNullOrEmpty(enc.ActiveStrategyId) ? "-" : enc.ActiveStrategyId)}"));

        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_script"), // 脚本缓存：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{enc.ScriptState} | negCache={enc.NegativeCacheCount} | prewarm={enc.PrewarmingTerritoryId} | duties={enc.LoadedDutyCount}"));

        if (!string.IsNullOrEmpty(enc.ScriptErrorSummary))
        {
            UiLayout.Spacer();
            UiBanner.Error(enc.ScriptErrorSummary);
        }

        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_arena"), // 场地门控：
            string.Create(
                CultureInfo.InvariantCulture,
                $"boss={(_coordinator.IsBossEngaged ? "YES" : "NO")} | gate={(_coordinator.LastArenaGateAllows ? "ALLOW" : "UNBOUNDED")} | dist={_coordinator.LastArenaSignedDistanceInside:F2}y | kind={_coordinator.LastArenaBounds.Kind}"));

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(_localization.Translate("mechanics.debug_section_solver")); // 求解与仲裁

        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_solver"), // 求解统计：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{stats.SolveMode} | thread={(stats.IsAsyncThreadRunning ? "ON" : "OFF")} | E={stats.Epoch} G={stats.LatestGeneration} | P0={(stats.IsP0InFlight ? "YES" : "NO")} | preempt={stats.PreemptedSolveCount} fail={stats.FailedSolveCount} | {stats.LastSolveDurationUs}us (EWMA {stats.EstimatedSolveLatencyMs:F1}ms)"));

        var minSdfText = float.IsFinite(res.TargetMinHazardSdf)
            ? res.TargetMinHazardSdf.ToString("F2", CultureInfo.InvariantCulture)
            : "inf";
        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_result"), // 最新结论：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{res.Tier} | {(res.NeedsMove ? "MOVE" : "STAY")} ({res.TargetPoint.X:F1}, {res.TargetPoint.Y:F1}) | sdf={minSdfText} | cand={res.EvaluatedCandidates} sipp={res.ExpandedSippNodes} | guard={stats.LastGuardReason} ({stats.GuardFallbackCount})"));

        var arbiterOwner = _movementArbiter is not null
            ? MovementOwnerLabels.Label(_movementArbiter.Owner)
            : "-";
        var lockReason = _movementArbiter?.LastLockReason.ToString() ?? "-";
        var holdSec = _movementArbiter?.LastDecision.RemainingHysteresisSec ?? 0f;
        MetricWrappedRow(
            _localization.Translate("mechanics.debug_metric_movement"), // 移动仲裁：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{(_coordinator.LastTakeoverActive ? "ACTIVE" : "IDLE")} ({_coordinator.LastTakeoverReason}) | {arbiterOwner} ({lockReason}) | hold={holdSec:F2}s"));
    }

    private void DrawDebugListsCardContent()
    {
        UiText.Label(_localization.Translate("mechanics.debug_lists_card")); // 实时队列与受击记录
        UiLayout.Divider();

        // 活跃危险源
        var hc = _coordinator.CopyActiveHazards(_hazardBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.hazards_header", hc)); // 活跃危险源：{0}
        if (hc == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.debug_none_empty")); // 当前无记录。
        }
        else
        {
            for (var i = 0; i < hc; i++)
            {
                ref readonly var h = ref _hazardBuffer[i];
                var ms = (int)MathF.Max(0f, h.RemainingSec * 1000f);
                UiText.Wrapped(string.Create(
                    CultureInfo.InvariantCulture,
                    $"[{i}] A:{h.ActionId} R:{h.RuleId} {h.Primitive.Kind} {ms}ms ({h.Source})"));
            }
        }

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        // 组合槽位
        var sc = _coordinator.CopySlotDebugEntries(_slotBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.slots_header", sc)); // 组合槽位：{0}
        if (sc == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.debug_none_empty")); // 当前无记录。
        }
        else
        {
            for (var i = 0; i < sc; i++)
            {
                ref readonly var s = ref _slotBuffer[i];
                UiText.Wrapped(string.Create(
                    CultureInfo.InvariantCulture,
                    $"S{s.StageIndex} R:{s.RuleId} self={s.SelfSlotIndex}(std={s.StandardSelfSlotIndex}) {s.GatePhase} {s.RebindReason} lock={s.IsSelfLocked} tabu=0x{s.TabuMask:X2}"));
            }
        }

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        // 意外受击记录
        var hitCount = _coordinator.CopyRecentUnplannedHits(_hitBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.hits_header", _coordinator.TotalUnplannedHitCount)); // 意外受击累计：{0}
        if (_coordinator.TotalUnplannedHitCount > 0)
        {
            var clearLabel = _localization.Translate("mechanics.debug.clear_hits"); // 清空受击记录
            var clearW = IslandButton.Measure(clearLabel, IslandButtonKind.Outline).X;
            if (ImGui.GetContentRegionAvail().X >= clearW + ImGui.GetStyle().ItemSpacing.X)
            {
                UiLayout.SameLine();
                var rightAvail = ImGui.GetContentRegionAvail().X;
                if (rightAvail > clearW)
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + rightAvail - clearW);
            }

            if (IslandButton.Draw("mechanics_clear_hits", clearLabel, IslandButtonKind.Outline, UiColors.Accent()))
                _coordinator.ClearUnplannedHitHistory();
        }

        if (hitCount == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_localization.Translate("mechanics.debug_none_empty")); // 当前无记录。
        }
        else
        {
            for (var i = 0; i < hitCount; i++)
            {
                ref readonly var hit = ref _hitBuffer[i];
                UiText.Wrapped(string.Create(
                    CultureInfo.InvariantCulture,
                    $"@{hit.SampledAtMs}ms A:{hit.ActionId} dmg={hit.Damage} ({hit.PlayerX:F1},{hit.PlayerZ:F1}) {hit.Hint}"));
            }
        }
    }

    private string ResolveConflictBlockedBannerText()
    {
        var pluginName = _conflictGuard?.ConflictingPluginName ?? string.Empty;
        var lang = _localization.CurrentLanguage;
        if (!string.Equals(_cachedConflictPluginName, pluginName, StringComparison.Ordinal)
            || !string.Equals(_cachedConflictLang, lang, StringComparison.Ordinal))
        {
            _cachedConflictPluginName = pluginName;
            _cachedConflictLang = lang;
            _cachedConflictBannerText = _localization.Translate("mechanics.conflict_blocked_tip", pluginName); // 检测到冲突插件 {0}，机制避险已自动关闭且禁止开启。请先停用该插件后再开启。
        }

        return _cachedConflictBannerText;
    }

    private static void MetricWrappedRow(string label, string value)
    {
        UiText.Disabled(label);
        UiLayout.SameLine();
        UiText.Wrapped(value);
    }

    private static bool CanPlaceNextMetricOnSameLine(string label, string value, float gapPx)
    {
        var style = ImGui.GetStyle();
        var needed = gapPx + ImGui.CalcTextSize(label).X + style.ItemSpacing.X + ImGui.CalcTextSize(value).X;
        return ImGui.GetContentRegionAvail().X >= needed;
    }

    private static bool CanPlaceNextCheckboxOnSameLine(string nextLabel)
    {
        var style = ImGui.GetStyle();
        var textW = ImGui.CalcTextSize(UiText.VisibleSpan(nextLabel)).X;
        var needed = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + textW + style.ItemSpacing.X;
        // 绘制后光标已回到下一行起点，须从上一项右缘量剩余宽度，避免长标签被卡片裁掉。
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        return ImGui.GetItemRectMax().X + needed <= right;
    }

    private bool RadarOption(string key, string hint, bool value, bool sameLine = false)
    {
        var label = _localization.Translate(key);
        if (sameLine && CanPlaceNextCheckboxOnSameLine(label))
            UiLayout.SameLine();
        if (ConfigCheckbox.Draw(label, ref value))
            _changed = true;
        SettingSearch.MarkLastItem(key);
        UiTooltip.ForLast(_localization.Translate(hint));
        return value;
    }
}
