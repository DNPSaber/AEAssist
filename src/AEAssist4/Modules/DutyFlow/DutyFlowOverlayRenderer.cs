using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 可选副本内精简浮岛状态卡片（受 <see cref="DutyFlowSettings.ShowInDutyOverlay"/> 控制，默认关闭零开销）。
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed class DutyFlowOverlayRenderer : IUiOverlayRenderer
{
    private const uint OverlayFadeId = 0x4446_4F56u; // "DFOV"
    private const float PanelRadius = 12f;
    private const float PanelPadX = 10f;
    private const float PanelPadY = 8f;

    private readonly Configuration _configuration;
    private readonly DutyFlowService _service;
    private readonly MovementArbiter _movementArbiter;
    private readonly IMemApiDuty _duty;

    /// <summary>构造副本流程精简浮层渲染器。</summary>
    public DutyFlowOverlayRenderer(
        Configuration configuration,
        DutyFlowService service,
        MovementArbiter movementArbiter,
        IMemApiDuty duty)
    {
        _configuration = configuration;
        _service = service;
        _movementArbiter = movementArbiter;
        _duty = duty;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (!_configuration.DutyFlow.ShowInDutyOverlay)
            return;

        if (_configuration.ShouldDisableInPvp(_duty.IsPvP()))
            return;

        var snap = _service.GetDebugSnapshot();
        var inDuty = _duty.IsBoundByDuty();
        if (!inDuty && snap.State == DutyCycleState.Stopped && !_service.IsRecording)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var style = new IslandPanelStyle(
            UiGlass.SurfaceAlpha(1f, UiGlass.PanelSurfaceAlpha),
            PanelRadius,
            PanelPadX,
            PanelPadY,
            Border: UiColors.IslandBorder,
            Shadow: true);
        using var theme = IslandTheme.Push(fadeId: OverlayFadeId);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        ImGui.SetNextWindowPos(new Vector2(24f * scale, 180f * scale), ImGuiCond.FirstUseEver);

        using var window = UiWindow.Begin(
            "###ae4_dutyflow_overlay",
            IslandPanel.WindowFlags | ImGuiWindowFlags.NoFocusOnAppearing);
        if (!window.Visible)
            return;

        using (IslandPanel.Begin(style))
        {
            var flow = snap.FlowSnapshot;
            var stateText = snap.IsPaused ? App.Loc("dutyflow.state.paused") : snap.State.ToString(); // 已暂停
            var dutyText = string.IsNullOrEmpty(snap.SelectedDutyKey) ? "-" : snap.SelectedDutyKey;
            UiText.Label(App.Loc("dutyflow.overlay.header", stateText, dutyText)); // 流程：{0} | {1}

            UiText.Label(App.Loc(
                "dutyflow.overlay.node",
                flow.NodeIndex,
                flow.TotalNodes,
                string.IsNullOrEmpty(flow.NodeId) ? "-" : flow.NodeId)); // 节点：[{0}/{1}] {2}

            var stuckStage = flow.StuckSnapshot.Stage;
            UiText.Label(App.Loc(
                "dutyflow.overlay.metrics",
                flow.Distance3DYalms,
                flow.WaitRemainingSec,
                _movementArbiter.Owner.ToString(),
                stuckStage.ToString())); // 距离：{0:F1}y | 剩余：{1:F1}s | 移动：{2} | 卡死：{3}

            var accent = UiColors.Accent();
            var pauseLabel = snap.IsPaused
                ? App.Loc("dutyflow.action.resume") // 继续
                : App.Loc("dutyflow.action.pause"); // 暂停
            if (IslandButton.Draw("##df-ov-pause", pauseLabel, IslandButtonKind.Chip, snap.IsPaused ? UiColors.Warning : accent))
            {
                if (snap.IsPaused)
                    _service.ResumeCycle();
                else
                    _service.PauseCycle();
            }

            UiLayout.SameLine();
            if (IslandButton.Draw("##df-ov-abort", App.Loc("dutyflow.action.abort"), IslandButtonKind.Outline, UiColors.Error)) // 中止
                _service.AbortCycle();

            UiLayout.SameLine();
            if (IslandButton.Draw("##df-ov-reload", App.Loc("dutyflow.action.reload"), IslandButtonKind.Primary, accent)) // 重载继续
                _service.ReloadAndResume(DutyFlowResumeMode.ByOriginalNodeId);
        }

        IslandPanel.DragSurfaceAt(
            "##df-overlay-drag",
            IslandPanel.LastBackingMin,
            IslandPanel.LastBackingMax - IslandPanel.LastBackingMin,
            out _);
    }
}
