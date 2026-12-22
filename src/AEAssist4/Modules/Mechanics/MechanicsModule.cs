using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.Mechanics;

/// <summary>ImGui Islands settings page for Mechanics avoidance solver and 2D tactical radar.</summary>
internal sealed class MechanicsModule : IModule
{
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly MechanicsCoordinator _coordinator;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsSolveDispatcher _solveDispatcher;

    /// <summary>Constructs the mechanics module UI page.</summary>
    public MechanicsModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        ILocalization localization,
        MechanicsCoordinator coordinator,
        EncounterHost encounterHost,
        MechanicsSolveDispatcher solveDispatcher)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _coordinator = coordinator;
        _encounterHost = encounterHost;
        _solveDispatcher = solveDispatcher;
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

                ImGui.TextUnformatted(_localization.Translate(
                    "mechanics.status_line",
                    _encounterHost.ActiveDutyKey ?? "-",
                    _coordinator.LastHazardCount,
                    _solveDispatcher.IsAsyncThreadRunning ? "ON" : "OFF")); // 当前副本与求解线程状态
            }
        }.Draw();

        new Card
        {
            Id = "mechanics_radar_card",
            Label = _localization.Translate("mechanics.radar_card"), // 2D 战术雷达
            ContentsAction = () =>
            {
                var radarEnabled = settings.Radar.Enabled;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.radar_enabled"), ref radarEnabled)) // 显示 2D 战术雷达
                {
                    settings.Radar.Enabled = radarEnabled;
                    changed = true;
                }

                var cameraUp = settings.Radar.Orientation == RadarOrientationMode.CameraUp;
                if (ConfigCheckbox.Draw(_localization.Translate("mechanics.radar_camera_up"), ref cameraUp)) // 镜头朝上
                {
                    settings.Radar.Orientation = cameraUp ? RadarOrientationMode.CameraUp : RadarOrientationMode.NorthUp;
                    changed = true;
                }
            }
        }.Draw();

        if (changed)
        {
            settings.Normalize();
            _coordinator.InvalidateEpoch();
            _configuration.Save(_pluginInterface);
        }
    }

    /// <inheritdoc />
    public void OnSelected() { }

    /// <inheritdoc />
    public void OnDeselected() { }
}
