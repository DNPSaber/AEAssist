using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 界面窄窗/高缩放越界与 HUD 一键重置位置完整性回归测试。
public sealed class UiSystemicFixesTests
{
    [Fact]
    public void SettingRowRightColumnAndHubCoordinateFieldsStayWithinBoundsOnNarrowAndHighScale()
    {
        // 宽窗口中文：两个坐标框维持 76 逻辑像素。
        var wideRight = SettingRow.ComputeRightColumnWidth(availableWidth: 650f, rightWidthLogical: 260f, scale: 1f);
        Assert.Equal(260f, wideRight);
        var wideZhField = AcrHubWindow.ComputeCoordinateFieldWidth(wideRight, buttonWidth: 64f, gap: 6f, scale: 1f);
        Assert.Equal(76f, wideZhField);
        Assert.True(wideZhField * 2f + 12f + 64f <= wideRight);

        // 宽窗口英文（较长按钮文本）：坐标框自适应微缩，总宽不超出右侧槽位。
        var wideEnField = AcrHubWindow.ComputeCoordinateFieldWidth(wideRight, buttonWidth: 100f, gap: 6f, scale: 1f);
        Assert.Equal(74f, wideEnField);
        Assert.True(wideEnField * 2f + 12f + 100f <= wideRight);

        // 窄窗口 + 1.5x 缩放（约 314px 卡片可用宽度）：槽位受 58% 限制，两个坐标框随之压缩不越界。
        var narrowRight = SettingRow.ComputeRightColumnWidth(availableWidth: 314f, rightWidthLogical: 260f, scale: 1.5f);
        Assert.True(narrowRight < 260f * 1.5f);
        var narrowGap = 6f * 1.5f;
        var narrowButton = 96f;
        var narrowField = AcrHubWindow.ComputeCoordinateFieldWidth(narrowRight, narrowButton, narrowGap, scale: 1.5f);
        Assert.True(narrowField < 76f * 1.5f);
        Assert.True(narrowField * 2f + narrowGap * 2f + narrowButton <= narrowRight);
    }

    [Fact]
    public void AcrComponentSelectWidthShrinksBelowDefaultInNarrowWindows()
    {
        // 宽窗口：短预览保持 200f，长预览扩展到 fitLogical。
        Assert.Equal(200f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 150f, availLogical: 400f));
        Assert.Equal(280f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 280f, availLogical: 400f));

        // 窄窗口：必须能缩到 200f 以下以贴合可用宽度，不再被 200f 下限锁死。
        Assert.Equal(130f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 150f, availLogical: 130f));
        Assert.Equal(110f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 260f, availLogical: 110f));

        // 极窄窗口保留可用最小宽度，非法可用宽度回退到目标宽度。
        Assert.Equal(48f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 150f, availLogical: 20f));
        Assert.Equal(200f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 150f, availLogical: 0f));
        Assert.Equal(200f, AcrComponentRenderer.ComputeSelectWidthLogical(200f, fitLogical: 150f, availLogical: float.NaN));
    }

    [Fact]
    public void UiLayoutClampedItemWidthPreservesWideLayoutAndPreventsNarrowOverflow()
    {
        // 宽窗口（1.0x，可用 650px，带 104px 右侧标签）：保持原逻辑宽度 320px。
        Assert.Equal(320f, UiLayout.ComputeClampedItemWidth(320f, scale: 1f, availableWidth: 650f, reservedRightWidth: 104f));

        // 680px @ 1.5x 窄卡片（可用 314px，右侧标签 136px）：控件与标签总宽不超 314px。
        var clampedLabeled = UiLayout.ComputeClampedItemWidth(320f, scale: 1.5f, availableWidth: 314f, reservedRightWidth: 136f);
        Assert.Equal(178f, clampedLabeled);
        Assert.True(clampedLabeled + 136f <= 314f);

        // 无标签控件在 1.5x 窄卡片内受可用宽度钳制。
        var clampedPlain = UiLayout.ComputeClampedItemWidth(240f, scale: 1.5f, availableWidth: 314f);
        Assert.Equal(314f, clampedPlain);

        // 极窄空间保留最小控件宽度且不越过可用宽度。
        var ultraNarrow = UiLayout.ComputeClampedItemWidth(320f, scale: 1.5f, availableWidth: 100f, reservedRightWidth: 136f);
        Assert.Equal(72f, ultraNarrow);
        Assert.True(ultraNarrow <= 100f);

        // ImGui 哨兵负宽原样透传；可用宽为 0 时按目标缩放返回。
        Assert.Equal(-1f, UiLayout.ComputeClampedItemWidth(-1f, scale: 1.5f, availableWidth: 314f));
        Assert.Equal(300f, UiLayout.ComputeClampedItemWidth(200f, scale: 1.5f, availableWidth: 0f));
    }

    [Fact]
    public void MechanicsRadarAndDutyFlowOverlaysSubscribeAndUnsubscribeHudResetAll()
    {
        var hudEdit = new HudEditModeService();
        var config = new Configuration();

        var radar = new MechanicsRadarOverlayRenderer(
            combat: null!,
            configuration: config,
            hudEditMode: hudEdit);
        Assert.False(radar.IsResetGeometryPending);

        hudEdit.RequestResetAll();
        Assert.True(radar.IsResetGeometryPending);

        radar.Dispose();
        var radarAfterDispose = new MechanicsRadarOverlayRenderer(combat: null!, configuration: config, hudEditMode: hudEdit);
        radarAfterDispose.Dispose();
        hudEdit.RequestResetAll();
        Assert.False(radarAfterDispose.IsResetGeometryPending);

        var radarPos = MechanicsRadarOverlayRenderer.ComputeDefaultWindowPos(new Vector2(100f, 50f), new Vector2(1280f, 720f), 1.5f);
        var radarSize = MechanicsRadarOverlayRenderer.ComputeDefaultWindowSize(1.5f);
        Assert.True(float.IsFinite(radarPos.X) && float.IsFinite(radarPos.Y));
        Assert.True(radarPos.X >= 100f && radarPos.X + radarSize.X <= 100f + 1280f);

        var dutyOverlay = new DutyFlowOverlayRenderer(
            configuration: config,
            service: null!,
            movementArbiter: null!,
            duty: null!,
            hudEditMode: hudEdit);
        Assert.False(dutyOverlay.IsResetPositionPending);

        hudEdit.RequestResetAll();
        Assert.True(dutyOverlay.IsResetPositionPending);

        dutyOverlay.Dispose();
        var dutyAfterDispose = new DutyFlowOverlayRenderer(config, null!, null!, null!, hudEdit);
        dutyAfterDispose.Dispose();
        hudEdit.RequestResetAll();
        Assert.False(dutyAfterDispose.IsResetPositionPending);

        var dutyPos = DutyFlowOverlayRenderer.ComputeDefaultWindowPos(new Vector2(20f, 10f), 1.5f);
        Assert.Equal(new Vector2(56f, 280f), dutyPos);
    }

    [Fact]
    public void DutyFlowOverlayShouldDraw_HidesIdleOverlayInNonDutyFlowDutiesLikeExtremeTrials()
    {
        // 复现 Issue #356 图一：极恩欧（T1362，无副本流程）中，DutyFlow 处于 Stopped 且未录制时，即使 ShowInDutyOverlay 为开也不应弹出空闲浮层。
        Assert.False(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: false,
            isBoundByDuty: true,
            currentState: DutyCycleState.Stopped,
            isRecording: false,
            hasFlowForCurrentTerritory: false));

        // 有对应副本流程的亲信本（如 T1040）开启浮层时保持可见。
        Assert.True(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: false,
            isBoundByDuty: true,
            currentState: DutyCycleState.Stopped,
            isRecording: false,
            hasFlowForCurrentTerritory: true));

        // 运行中或录制中始终可见（含切本期间）。
        Assert.True(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: false,
            isBoundByDuty: false,
            currentState: DutyCycleState.Queueing,
            isRecording: false,
            hasFlowForCurrentTerritory: false));
        Assert.True(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: false,
            isBoundByDuty: true,
            currentState: DutyCycleState.Stopped,
            isRecording: true,
            hasFlowForCurrentTerritory: false));

        // 浮层关闭或 PvP 禁用时恒不绘制。
        Assert.False(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: false,
            disabledInPvp: false,
            isBoundByDuty: true,
            currentState: DutyCycleState.Queueing,
            isRecording: false,
            hasFlowForCurrentTerritory: true));
        Assert.False(DutyFlowOverlayRenderer.ShouldDrawOverlay(
            showInDutyOverlay: true,
            disabledInPvp: true,
            isBoundByDuty: true,
            currentState: DutyCycleState.Queueing,
            isRecording: false,
            hasFlowForCurrentTerritory: true));
    }

    [Fact]
    public void RotationOverlayResetAllResetsStandalonePanelsAndNoSessionHostConfigAndUnsubscribes()
    {
        var owner = new SettingsOwner(new RotationIdentity(new("pkg"), new("rot")));
        var layout = new OverlayLayout(
            OverlayLayoutLimits.SchemaVersion,
            owner,
            Revision: 3,
            Panes:
            [
                new OverlayPaneLayout("controls", Visible: true, X: 900f, Y: 500f, PerRow: 4, Alpha: 0.8, Locked: false, ["a", "b"], []),
                new OverlayPaneLayout("hotkeys", Visible: true, X: 950f, Y: 600f, PerRow: 8, Alpha: 0.8, Locked: true, ["k1"], []),
            ],
            AccentColor: OverlayLayoutLimits.DefaultAccentColor(),
            Clickthrough: false)
        {
            CapsuleX = 640f,
            CapsuleY = 320f,
            StandalonePanels =
            [
                new StandalonePanelLayout("panel-a", PoppedOut: true, Visible: true, X: 1400f, Y: 800f, Alpha: 0.75, Locked: true),
                new StandalonePanelLayout("panel-b", PoppedOut: true, Visible: false, X: 1500f, Y: 850f, Alpha: 0.65, Locked: false),
            ],
        };

        var viewportPos = new Vector2(10f, 20f);
        var viewportSize = new Vector2(1920f, 1080f);
        var reset = RotationOverlayRenderer.BuildResetAllLayout(layout, viewportPos, viewportSize);

        Assert.Null(reset.CapsuleX);
        Assert.Null(reset.CapsuleY);
        Assert.NotEqual(900f, reset.Panes[0].X);
        Assert.NotEqual(950f, reset.Panes[1].X);

        Assert.Equal(2, reset.StandalonePanels.Count);
        Assert.Equal(viewportPos.X + OverlayLayoutLimits.DefaultOriginX + 360f, reset.StandalonePanels[0].X);
        Assert.Equal(viewportPos.Y + OverlayLayoutLimits.DefaultOriginY, reset.StandalonePanels[0].Y);
        Assert.True(reset.StandalonePanels[0].PoppedOut);
        Assert.True(reset.StandalonePanels[0].Visible);
        Assert.True(reset.StandalonePanels[0].Locked);
        Assert.Equal(0.75, reset.StandalonePanels[0].Alpha);

        Assert.Equal(viewportPos.X + OverlayLayoutLimits.DefaultOriginX + 384f, reset.StandalonePanels[1].X);
        Assert.Equal(viewportPos.Y + OverlayLayoutLimits.DefaultOriginY + 24f, reset.StandalonePanels[1].Y);
        Assert.True(reset.StandalonePanels[1].PoppedOut);
        Assert.False(reset.StandalonePanels[1].Visible);

        // 无活跃职业会话时，HUD 一键重置仍应清空宿主配置中的共享浮层与状态胶囊坐标并落盘，且在 Dispose 后不再响应。
        using var configDir = new TemporaryDirectory();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        var hudEdit = new HudEditModeService();
        var config = new Configuration
        {
            SharedOverlay = new SharedOverlaySettings
            {
                Controls = new SharedOverlayPaneSettings { X = 420f, Y = 210f, Visible = false, Locked = false },
                Hotkeys = new SharedOverlayPaneSettings { X = 520f, Y = 310f, Visible = true, Locked = true },
            },
            StatusCapsule = new StatusCapsuleSettings { X = 600f, Y = 120f, Scale = 1.2f, Visible = true },
        };
        using var ui = new RotationUiService(config, plugin);
        var renderer = new RotationOverlayRenderer(
            ui,
            dispatcher: null!,
            clock: null!,
            icons: null!,
            action: null!,
            combatRoutine: null!,
            configuration: config,
            hudEditMode: hudEdit,
            pluginInterface: plugin);

        hudEdit.RequestResetAll();
        Assert.Null(config.SharedOverlay!.Controls!.X);
        Assert.Null(config.SharedOverlay.Controls.Y);
        Assert.False(config.SharedOverlay.Controls.Visible);
        Assert.Null(config.SharedOverlay.Hotkeys!.X);
        Assert.Null(config.SharedOverlay.Hotkeys.Y);
        Assert.Null(config.StatusCapsule!.X);
        Assert.Null(config.StatusCapsule.Y);
        Assert.Equal(1.2f, config.StatusCapsule.Scale);

        var persisted = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        Assert.Null(persisted.SharedOverlay?.Controls?.X);
        Assert.Null(persisted.SharedOverlay?.Hotkeys?.Y);
        Assert.Null(persisted.StatusCapsule?.X);
        Assert.Equal(1.2f, persisted.StatusCapsule?.Scale);

        renderer.Dispose();
        config.SharedOverlay = new SharedOverlaySettings
        {
            Controls = new SharedOverlayPaneSettings { X = 777f, Y = 888f },
        };
        config.StatusCapsule = new StatusCapsuleSettings { X = 333f, Y = 444f };

        hudEdit.RequestResetAll();
        Assert.Equal(777f, config.SharedOverlay.Controls!.X);
        Assert.Equal(333f, config.StatusCapsule.X);
    }
}
