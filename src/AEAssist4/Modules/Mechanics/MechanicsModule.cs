using System.Globalization;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Movement;
using Dalamud.Plugin;

namespace AEAssist4.Mechanics;

/// <summary>ImGui Islands settings page for Mechanics avoidance solver, 2D radar, 3D guides, and diagnostics.</summary>
internal sealed class MechanicsModule : IModule
{
    private const int MaxDisplayedHazards = 16;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly MechanicsCoordinator _coordinator;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MovementArbiter? _movementArbiter;

    private readonly RadarHazardItem[] _hazardBuffer = new RadarHazardItem[MaxDisplayedHazards];
    private readonly SlotDebugEntry[] _slotBuffer = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly UnplannedHitRecord[] _hitBuffer = new UnplannedHitRecord[MechanicsUnplannedHitTracker.RingCapacity];
    private bool _debugExpanded;

    /// <summary>Constructs the mechanics module UI page.</summary>
    public MechanicsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        ILocalization localization,
        MechanicsCoordinator coordinator,
        EncounterHost encounterHost,
        MechanicsSolveDispatcher solveDispatcher,
        MovementArbiter? movementArbiter = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _coordinator = coordinator;
        _encounterHost = encounterHost;
        _solveDispatcher = solveDispatcher;
        _movementArbiter = movementArbiter;
    }

    /// <inheritdoc />
    public ModuleInfo Info => new(
        "mechanics",
        _localization.Translate("module.mechanics"), // 机制避险
        ModuleOrder.Mechanics,
        _localization.Translate("mechanics.subtitle")); // 几何避险求解与战术雷达

    /// <inheritdoc />
    public void DrawContent()
    {
        var settings = _configuration.Mechanics;
        var changed = false;

        new Card
        {
            Id = "mechanics_core_card",
            Label = _localization.Translate("mechanics.core_card"), // 避险求解器
            ContentsAction = () =>
            {
                var enabled = settings.Enabled;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.enabled"), ref enabled)) // 启用机制避险
                {
                    settings.Enabled = enabled;
                    changed = true;
                }

                var controlMovement = settings.ControlMovement;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.control_movement"), ref controlMovement)) // 允许控制移动（关闭为纯视觉辅助）
                {
                    settings.ControlMovement = controlMovement;
                    changed = true;
                }

                var asyncEnabled = settings.AsyncSolverEnabled;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.async_solver"), ref asyncEnabled)) // 启用后台异步求解
                {
                    settings.AsyncSolverEnabled = asyncEnabled;
                    changed = true;
                }

                var autoSprint = settings.AutoSprintEnabled;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.auto_sprint"), ref autoSprint)) // 危险窗口自动冲刺
                {
                    settings.AutoSprintEnabled = autoSprint;
                    changed = true;
                }

                var extraClearance = settings.Coop.ExtraSafetyClearanceYalms;
                if (UiInput.SliderFloat(_localization.Translate("mechanics.extra_safety_clearance"), ref extraClearance, 0f, 3.0f, "%.1f y")) // 危险边缘额外距离
                {
                    settings.Coop.ExtraSafetyClearanceYalms = MathF.Round(extraClearance * 10f) * 0.1f;
                    changed = true;
                }
                UiTooltip.ForLast(_localization.Translate("mechanics.extra_safety_clearance_hint")); // 躲避时在危险区边缘外额外留出的距离（雅尔姆），空间紧张时自动缩小距离（0 最小边距）。

                var modeKey = !settings.ComputeIsEffectivelyActive()
                    ? "mechanics.mode_idle" // 休眠（零占用）
                    : (settings.Enabled && settings.ControlMovement
                        ? "mechanics.mode_takeover" // 强制接管模式
                        : "mechanics.mode_assist"); // 纯视觉辅助模式
                UiText.Label(_localization.Translate(
                    "mechanics.status_line",
                    _encounterHost.ActiveDutyKey ?? "-",
                    _coordinator.LastHazardCount,
                    _solveDispatcher.IsAsyncThreadRunning ? "ON" : "OFF")); // 当前副本与求解线程状态
                UiText.Wrapped(_localization.Translate(modeKey)); // 当前运行模式说明
            }
        }.Draw();

        new Card
        {
            Id = "mechanics_radar_card",
            Label = _localization.Translate("mechanics.radar_card"), // 2D 战术雷达与 3D 辅助线
            ContentsAction = () =>
            {
                var radarEnabled = settings.Radar.Enabled;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.radar_enabled"), ref radarEnabled)) // 显示 2D 战术雷达
                {
                    settings.Radar.Enabled = radarEnabled;
                    changed = true;
                }

                var sceneEnabled = settings.Radar.ShowWorld3DOverlay;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.scene_guide_enabled"), ref sceneEnabled)) // 显示 3D 场景辅助线
                {
                    settings.Radar.ShowWorld3DOverlay = sceneEnabled;
                    changed = true;
                }
                UiTooltip.ForLast(_localization.Translate("mechanics.scene_guide_enabled_hint")); // 在 3D 场景中仅绘制自身到安全点的引导线与目标圆环。

                var cameraUp = settings.Radar.Orientation == RadarOrientationMode.CameraUp;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.radar_camera_up"), ref cameraUp)) // 镜头朝上
                {
                    settings.Radar.Orientation = cameraUp ? RadarOrientationMode.CameraUp : RadarOrientationMode.NorthUp;
                    changed = true;
                }

                var showSippPath = settings.Debug.ShowSippPath;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.debug_sipp_path"), ref showSippPath)) // 调试图层：SIPP 路径点
                {
                    settings.Debug.ShowSippPath = showSippPath;
                    changed = true;
                }

                var showHazardLabels = settings.Debug.ShowHazardLabels;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.debug_hazard_labels"), ref showHazardLabels)) // 调试图层：危险 ID 与倒计时
                {
                    settings.Debug.ShowHazardLabels = showHazardLabels;
                    changed = true;
                }

                var showSlotAnchors = settings.Debug.ShowSlotAnchors;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.debug_slot_anchors"), ref showSlotAnchors)) // 调试图层：槽位锚点
                {
                    settings.Debug.ShowSlotAnchors = showSlotAnchors;
                    changed = true;
                }

                var showCorridor = settings.Debug.ShowCorridorCells;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.debug_corridor_cells"), ref showCorridor)) // 调试图层：走廊粗格中心
                {
                    settings.Debug.ShowCorridorCells = showCorridor;
                    changed = true;
                }
            }
        }.Draw();

        var debugSummary = _debugExpanded
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{_solveDispatcher.LastSolveMode} | {_coordinator.LastHazardCount}H | {_coordinator.TotalUnplannedHitCount}Hit");

        CollapsibleCard.Draw(
            "mechanics_debug_card",
            _localization.Translate("mechanics.debug.card"), // 调试诊断详情
            IslandGlyph.Search,
            UiColors.Info,
            ref _debugExpanded,
            DrawDebugDetails,
            summary: debugSummary);

        if (changed)
        {
            settings.Normalize();
            _coordinator.InvalidateEpoch();
            _configuration.Save(_pluginInterface);
        }
    }

    private void DrawDebugDetails()
    {
        var enc = _coordinator.GetEncounterDebugInfo();
        var stats = _coordinator.GetSolveStats();
        var res = stats.LastResult;

        UiText.Label(_localization.Translate(
            "mechanics.debug.engine_line",
            enc.TerritoryId,
            string.IsNullOrEmpty(enc.DutyKey) ? "-" : enc.DutyKey,
            string.IsNullOrEmpty(enc.ActiveStageId) ? "-" : enc.ActiveStageId,
            enc.DeclarativeRuleCount,
            enc.ActiveEffectCount,
            string.IsNullOrEmpty(enc.ActiveStrategyId) ? "-" : enc.ActiveStrategyId)); // 副本/阶段/规则/攻略

        UiText.Label(_localization.Translate(
            "mechanics.debug.script_line",
            enc.ScriptState,
            enc.NegativeCacheCount,
            enc.PrewarmingTerritoryId,
            enc.LoadedDutyCount)); // 脚本状态与负缓存
        if (!string.IsNullOrEmpty(enc.ScriptErrorSummary))
            UiText.Wrapped(enc.ScriptErrorSummary);

        UiText.Label(_localization.Translate(
            "mechanics.debug.arena_line",
            _coordinator.IsBossEngaged ? "YES" : "NO",
            _coordinator.LastArenaGateAllows ? "ALLOW" : "UNBOUNDED",
            _coordinator.LastArenaSignedDistanceInside.ToString("F2", CultureInfo.InvariantCulture),
            _coordinator.LastArenaBounds.Kind)); // 场地门控状态

        UiText.Label(_localization.Translate(
            "mechanics.debug.solver_line",
            stats.SolveMode,
            stats.IsAsyncThreadRunning ? "ON" : "OFF",
            stats.Epoch,
            stats.LatestGeneration,
            stats.IsP0InFlight ? "YES" : "NO",
            stats.PreemptedSolveCount,
            stats.FailedSolveCount,
            stats.LastSolveDurationUs,
            stats.EstimatedSolveLatencyMs.ToString("F1", CultureInfo.InvariantCulture))); // 求解线程与耗时统计

        UiText.Label(_localization.Translate(
            "mechanics.debug.result_line",
            res.Tier,
            res.NeedsMove ? "MOVE" : "STAY",
            res.TargetPoint.X.ToString("F1", CultureInfo.InvariantCulture),
            res.TargetPoint.Y.ToString("F1", CultureInfo.InvariantCulture),
            float.IsFinite(res.TargetMinHazardSdf) ? res.TargetMinHazardSdf.ToString("F2", CultureInfo.InvariantCulture) : "inf",
            res.EvaluatedCandidates,
            res.ExpandedSippNodes,
            stats.LastGuardReason,
            stats.GuardFallbackCount)); // 求解结论与护栏状态

        var arbiterOwner = _movementArbiter?.Owner.ToString() ?? "-";
        var lockReason = _movementArbiter?.LastLockReason.ToString() ?? "-";
        var holdSec = _movementArbiter?.LastDecision.RemainingHysteresisSec ?? 0f;
        UiText.Label(_localization.Translate(
            "mechanics.debug.movement_line",
            _coordinator.LastTakeoverActive ? "ACTIVE" : "IDLE",
            _coordinator.LastTakeoverReason,
            arbiterOwner,
            lockReason,
            holdSec.ToString("F2", CultureInfo.InvariantCulture))); // 移动接管与仲裁状态

        var hc = _coordinator.CopyActiveHazards(_hazardBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.hazards_header", hc)); // 活跃危险源列表
        for (var i = 0; i < hc; i++)
        {
            ref readonly var h = ref _hazardBuffer[i];
            var ms = (int)MathF.Max(0f, h.RemainingSec * 1000f);
            UiText.Label(string.Create(
                CultureInfo.InvariantCulture,
                $"  [{i}] A:{h.ActionId} R:{h.RuleId} {h.Primitive.Kind} {ms}ms ({h.Source})"));
        }

        var sc = _coordinator.CopySlotDebugEntries(_slotBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.slots_header", sc)); // 组合槽位分配
        for (var i = 0; i < sc; i++)
        {
            ref readonly var s = ref _slotBuffer[i];
            UiText.Label(string.Create(
                CultureInfo.InvariantCulture,
                $"  S{s.StageIndex} R:{s.RuleId} self={s.SelfSlotIndex}(std={s.StandardSelfSlotIndex}) {s.GatePhase} {s.RebindReason} lock={s.IsSelfLocked} tabu=0x{s.TabuMask:X2}"));
        }

        var hitCount = _coordinator.CopyRecentUnplannedHits(_hitBuffer);
        UiText.Label(_localization.Translate("mechanics.debug.hits_header", _coordinator.TotalUnplannedHitCount)); // 意外吃机制记录
        for (var i = 0; i < hitCount; i++)
        {
            ref readonly var hit = ref _hitBuffer[i];
            UiText.Label(string.Create(
                CultureInfo.InvariantCulture,
                $"  @{hit.SampledAtMs}ms A:{hit.ActionId} dmg={hit.Damage} ({hit.PlayerX:F1},{hit.PlayerZ:F1}) {hit.Hint}"));
        }

        if (_coordinator.TotalUnplannedHitCount > 0
            && IslandButton.Draw(
                "mechanics_clear_hits",
                _localization.Translate("mechanics.debug.clear_hits"), // 清空受击记录
                IslandButtonKind.Outline,
                UiColors.Accent()))
        {
            _coordinator.ClearUnplannedHitHistory();
        }
    }

    /// <inheritdoc />
    public void OnSelected() { }

    /// <inheritdoc />
    public void OnDeselected() { }
}
