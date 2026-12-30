using System.Globalization;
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
public sealed class DutyFlowOverlayRenderer : IUiOverlayRenderer, IDisposable
{
    private const uint OverlayFadeId = 0x4446_4F56u; // "DFOV"
    private const float PanelRadius = 12f;
    private const float PanelPadX = 12f;
    private const float PanelPadY = 9f;
    private const float StatusDotRadius = 4f;
    private const float ProgressMinWidth = 228f;
    private const float ProgressHeight = 20f;

    private readonly Configuration _configuration;
    private readonly DutyFlowService _service;
    private readonly MovementArbiter _movementArbiter;
    private readonly IMemApiDuty _duty;
    private readonly HudEditModeService? _hudEditMode;
    private bool _resetPositionPending;
    private int _cachedNodeIndex = -1;
    private int _cachedTotalNodes = -1;
    private string? _cachedNodeId;
    private string _cachedNodeOverlayText = string.Empty;
    private int _cachedDistTenths = int.MinValue;
    private string? _cachedDistTemplate;
    private string _cachedDistText = string.Empty;
    private int _cachedWaitTenths = int.MinValue;
    private string? _cachedWaitTemplate;
    private string _cachedWaitText = string.Empty;
    private int _cachedCompletedRuns = -1;
    private int _cachedTargetRuns = -1;
    private string _cachedRunsText = string.Empty;

    /// <summary>构造副本流程精简浮层渲染器。</summary>
    public DutyFlowOverlayRenderer(
        Configuration configuration,
        DutyFlowService service,
        MovementArbiter movementArbiter,
        IMemApiDuty duty,
        HudEditModeService? hudEditMode = null)
    {
        _configuration = configuration;
        _service = service;
        _movementArbiter = movementArbiter;
        _duty = duty;
        _hudEditMode = hudEditMode;
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested += OnHudEditResetAll;
    }

    /// <summary>注销 HUD 布局编辑器的重置事件订阅。</summary>
    public void Dispose()
    {
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested -= OnHudEditResetAll;
    }

    internal bool IsResetPositionPending => _resetPositionPending;

    private void OnHudEditResetAll() => _resetPositionPending = true;

    internal static Vector2 ComputeDefaultWindowPos(Vector2 viewportWorkPos, float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        return new Vector2(viewportWorkPos.X + 24f * safeScale, viewportWorkPos.Y + 180f * safeScale);
    }

    /// <summary>浮层快捷重载继续模式：若角色已远偏当前节点或不在同楼层，自动就近匹配有效节点避免回退旧锚点。</summary>
    internal static DutyFlowResumeMode ResolveQuickReloadMode(in DutyFlowDebugSnapshot flow) =>
        flow.TotalNodes > 0 && (flow.HorizontalDistanceYalms > 35f || MathF.Abs(flow.HeightDeltaYalms) > 5f)
            ? DutyFlowResumeMode.NearestValidNode
            : DutyFlowResumeMode.ByOriginalNodeId;

    /// <summary>判定副本流程精简浮层是否应绘制：未运行且未录制时，仅在存在对应副本流程的副本内展示，避免高难/无流程副本误弹出空闲卡片。</summary>
    internal static bool ShouldDrawOverlay(
        bool showInDutyOverlay,
        bool disabledInPvp,
        bool isBoundByDuty,
        DutyCycleState currentState,
        bool isRecording,
        bool hasFlowForCurrentTerritory)
    {
        if (!showInDutyOverlay || disabledInPvp)
            return false;

        if (currentState != DutyCycleState.Stopped || isRecording)
            return true;

        return isBoundByDuty && hasFlowForCurrentTerritory;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (!_configuration.DutyFlow.ShowInDutyOverlay)
            return;

        if (_configuration.ShouldDisableInPvp(_duty.IsPvP()))
            return;

        var isBoundByDuty = _duty.IsBoundByDuty();
        var currentState = _service.CurrentState;
        var isRecording = _service.IsRecording;
        var hasFlowForCurrentTerritory = currentState == DutyCycleState.Stopped && !isRecording && isBoundByDuty
            && _service.HasFlowForTerritory(_duty.GetCurrentTerritoryId());
        if (!ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: false,
            isBoundByDuty,
            currentState,
            isRecording,
            hasFlowForCurrentTerritory))
        {
            return;
        }

        var snap = _service.GetDebugSnapshot();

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
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(
            ComputeDefaultWindowPos(viewport.WorkPos, scale),
            _resetPositionPending ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
        _resetPositionPending = false;

        using var window = UiWindow.Begin(
            "###ae4_dutyflow_overlay",
            IslandPanel.WindowFlags | ImGuiWindowFlags.NoFocusOnAppearing);
        if (!window.Visible)
            return;

        using (IslandPanel.Begin(style))
        {
            var flow = snap.FlowSnapshot;
            var accent = UiColors.Accent();
            var stateColor = DutyFlowUiLabels.CycleStateColor(snap.State, snap.IsPaused);
            var stateText = DutyFlowUiLabels.CycleStateLabel(snap.State, snap.IsPaused);
            var isRunning = snap.State is not (DutyCycleState.Stopped or DutyCycleState.Error or DutyCycleState.Finished);

            // 首行：呼吸状态圆点 + 本地化状态名 + 当前副本名 + 可选轮次计数
            DrawHeaderRow(stateText, stateColor, isRunning && !snap.IsPaused, snap.SelectedDutyKey, snap.CompletedRuns, snap.TargetRuns, scale);

            UiLayout.Spacer();

            // 进度行：有节点时绘制内嵌节点信息的进度条，无节点时显示弱化等待态
            if (flow.TotalNodes > 0)
            {
                var nodeName = string.IsNullOrEmpty(flow.NodeId) ? "-" : flow.NodeId;
                if (_cachedNodeIndex != flow.NodeIndex
                    || _cachedTotalNodes != flow.TotalNodes
                    || !string.Equals(_cachedNodeId, nodeName, StringComparison.Ordinal))
                {
                    _cachedNodeIndex = flow.NodeIndex;
                    _cachedTotalNodes = flow.TotalNodes;
                    _cachedNodeId = nodeName;
                    _cachedNodeOverlayText = string.Create(CultureInfo.InvariantCulture, $"[{flow.NodeIndex}/{flow.TotalNodes}] {nodeName}");
                }
                var fraction = Math.Clamp((float)flow.NodeIndex / flow.TotalNodes, 0f, 1f);
                DrawNodeProgressBar(_cachedNodeOverlayText, fraction, snap.IsPaused ? UiColors.StatePaused : accent, scale);
            }
            else
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Label(App.Loc("dutyflow.overlay.idle_node_status")); // 等待进入副本流程
            }

            // 指标行：弱化小字展示距离、剩余等待与本地化移动持锁；仅异常阶段显示防卡死徽章
            var owner = _movementArbiter.Owner;
            var distTemplate = App.Loc("dutyflow.overlay.dist_status");
            var distTenths = (int)MathF.Round(flow.Distance3DYalms * 10f);
            if (_cachedDistTenths != distTenths || !string.Equals(_cachedDistTemplate, distTemplate, StringComparison.Ordinal))
            {
                _cachedDistTenths = distTenths;
                _cachedDistTemplate = distTemplate;
                _cachedDistText = string.Format(CultureInfo.CurrentCulture, distTemplate, distTenths * 0.1f); // 距离 {0:F1}y
            }
            var distText = _cachedDistText;
            var moveText = MovementOwnerLabels.Label(owner);
            var smallSize = UiFont.SmallSize;
            var mutedCol = ImGui.GetColorU32(UiColors.TextMuted());
            var moveCol = ImGui.GetColorU32(MovementOwnerLabels.Color(owner));
            var sep = "  ·  ";

            var rowMin = ImGui.GetCursorScreenPos();
            var drawList = ImGui.GetWindowDrawList();
            var x = rowMin.X;
            var distSize = UiFont.Measure(distText, smallSize);
            UiFont.Draw(drawList, new Vector2(x, rowMin.Y), mutedCol, distText, smallSize);
            x += distSize.X;

            if (flow.WaitRemainingSec > 0.05f)
            {
                var waitTemplate = App.Loc("dutyflow.overlay.wait_status");
                var waitTenths = (int)MathF.Round(flow.WaitRemainingSec * 10f);
                if (_cachedWaitTenths != waitTenths || !string.Equals(_cachedWaitTemplate, waitTemplate, StringComparison.Ordinal))
                {
                    _cachedWaitTenths = waitTenths;
                    _cachedWaitTemplate = waitTemplate;
                    _cachedWaitText = string.Format(CultureInfo.CurrentCulture, waitTemplate, waitTenths * 0.1f); // 余 {0:F1}s
                }
                var waitText = _cachedWaitText;
                var sepSize = UiFont.Measure(sep, smallSize);
                UiFont.Draw(drawList, new Vector2(x, rowMin.Y), mutedCol, sep, smallSize);
                x += sepSize.X;
                var waitSize = UiFont.Measure(waitText, smallSize);
                UiFont.Draw(drawList, new Vector2(x, rowMin.Y), mutedCol, waitText, smallSize);
                x += waitSize.X;
            }

            var moveSepSize = UiFont.Measure(sep, smallSize);
            UiFont.Draw(drawList, new Vector2(x, rowMin.Y), mutedCol, sep, smallSize);
            x += moveSepSize.X;
            var moveSize = UiFont.Measure(moveText, smallSize);
            UiFont.Draw(drawList, new Vector2(x, rowMin.Y), moveCol, moveText, smallSize);
            x += moveSize.X;

            ImGui.Dummy(new Vector2(MathF.Max(1f, x - rowMin.X), distSize.Y));

            var stuckStage = flow.StuckSnapshot.Stage;
            if (stuckStage != StuckRecoveryStage.Normal)
            {
                UiLayout.SameLine();
                StatusBadge.Warning(DutyFlowUiLabels.StuckStageLabel(stuckStage));
            }

            UiLayout.Spacer();

            // 操作行：暂停/继续、中止、重载继续
            var pauseLabel = snap.IsPaused
                ? App.Loc("dutyflow.action.resume") // 继续
                : App.Loc("dutyflow.action.pause"); // 暂停
            var pauseKind = snap.IsPaused ? IslandButtonKind.Primary : IslandButtonKind.Chip;
            var pauseColor = snap.IsPaused ? UiColors.StateRunning : UiColors.StatePaused;
            if (IslandButton.Draw("##df-ov-pause", pauseLabel, pauseKind, pauseColor))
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
            if (IslandButton.Draw("##df-ov-reload", App.Loc("dutyflow.action.reload"), IslandButtonKind.Bordered, accent)) // 重载继续
                _service.ReloadAndResume(ResolveQuickReloadMode(in flow));
        }

        IslandPanel.DragSurfaceAt(
            "##df-overlay-drag",
            IslandPanel.LastBackingMin,
            IslandPanel.LastBackingMax - IslandPanel.LastBackingMin,
            out _);
    }

    private void DrawHeaderRow(
        string stateText,
        Vector4 stateColor,
        bool pulse,
        string? dutyKey,
        int completedRuns,
        int targetRuns,
        float scale)
    {
        var lineH = ImGui.GetTextLineHeight();
        var dotR = StatusDotRadius * scale;
        var dotSlotW = (dotR * 2f + 6f * scale);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        UiFx.DrawStatusDot(
            drawList,
            new Vector2(pos.X + dotR + 2f * scale, pos.Y + lineH * 0.5f),
            dotR,
            stateColor,
            ImGui.GetTime(),
            pulse);
        ImGui.Dummy(new Vector2(dotSlotW, lineH));
        UiLayout.SameLine(0f, 0f);

        using (UiColors.Push(ImGuiCol.Text, stateColor))
            UiText.Label(stateText);

        if (!string.IsNullOrEmpty(dutyKey))
        {
            UiLayout.SameLine(0f, 6f * scale);
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label("·");
            UiLayout.SameLine(0f, 6f * scale);
            UiText.Label(dutyKey);
        }

        if (targetRuns > 0)
        {
            if (_cachedCompletedRuns != completedRuns || _cachedTargetRuns != targetRuns)
            {
                _cachedCompletedRuns = completedRuns;
                _cachedTargetRuns = targetRuns;
                _cachedRunsText = string.Create(CultureInfo.InvariantCulture, $"{completedRuns}/{targetRuns}");
            }
            UiLayout.SameLine(0f, 8f * scale);
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(_cachedRunsText);
        }
    }

    private static void DrawNodeProgressBar(string overlayText, float fraction, Vector4 fillColor, float scale)
    {
        var smallSize = UiFont.SmallSize;
        var textSize = UiFont.Measure(overlayText, smallSize);
        // Using the auto-sized window's available width would add drag padding every frame.
        var desiredWidth = MathF.Max(ProgressMinWidth * scale, textSize.X + 12f * scale);
        var width = MathF.Min(desiredWidth, MathF.Max(1f, ImGui.GetMainViewport().WorkSize.X - 2f * PanelPadX * scale));
        var height = MathF.Max(ProgressHeight * scale, ImGui.GetTextLineHeight() + 4f * scale);
        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(width, height);
        var rounding = height * 0.3f;
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.ProgressTrack), rounding);
        var clamped = Math.Clamp(fraction, 0f, 1f);
        if (clamped > 0f)
        {
            var fillMax = new Vector2(min.X + width * clamped, max.Y);
            drawList.AddRectFilled(min, fillMax, ImGui.GetColorU32(fillColor with { W = 0.78f }), rounding);
        }
        drawList.AddRect(min, max, ImGui.GetColorU32(UiColors.ProgressBorder), rounding);

        var textPos = new Vector2(
            MathF.Max(min.X + 6f * scale, min.X + (width - textSize.X) * 0.5f),
            min.Y + (height - textSize.Y) * 0.5f);
        using (new ClipRectScope(drawList, min + new Vector2(4f * scale, 0f), max - new Vector2(4f * scale, 0f), true))
        {
            UiFont.Draw(drawList, textPos, ImGui.GetColorU32(UiColors.TextPrimary), overlayText, smallSize);
        }

        ImGui.Dummy(new Vector2(width, height));
    }
}
