using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine.Ui;

// 首次浮层开关精简与自定义引导弹窗：全局仅弹出一次，非战斗且非 HUD 编辑态展示，
// 支持当场点亮当前职业开关眼睛或一键跳转至 ACR 总览「自定义面板」页。
internal static class OverlayControlsOnboardingPopup
{
    internal const string WindowId = "###acr-controls-onboarding";
    private const uint FadeId = 0xAE000009u;

    internal static bool ShouldShow(
        bool onboardingPending,
        bool inCombat,
        bool hideInPvp,
        bool hudEditActive,
        OverlayPaneLayout? controlsPane)
        => onboardingPending
           && !inCombat
           && !hideInPvp
           && !hudEditActive
           && controlsPane is { Order.Count: > 0 };

    internal static void Draw(
        IRotationUiSession session,
        OverlayPaneLayout controlsPane,
        string rotationDisplayName,
        Vector4 accent,
        IMemApiData? data,
        Func<OverlayLayout, bool> applyLayout,
        Action onComplete,
        Action onOpenPanels)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var size = new Vector2(440f * scale, 430f * scale);
        var pos = new Vector2(
            viewport.Pos.X + MathF.Max(16f * scale, (viewport.Size.X - size.X) * 0.5f),
            viewport.Pos.Y + MathF.Max(88f * scale, viewport.Size.Y * 0.18f));
        ImGui.SetNextWindowPos(pos, ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(size, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(380f * scale, 300f * scale), new Vector2(640f * scale, 720f * scale));

        var open = true;
        using var theme = IslandTheme.Push(accent, fadeId: FadeId);
        var title = App.Loc("combat.onboarding_title"); // 自定义浮层开关
        using var window = UiWindow.Begin(
            $"{title}{WindowId}",
            ref open,
            ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse);
        if (!open)
        {
            onComplete();
            return;
        }

        if (!window.Visible)
            return;

        UiText.Wrapped(App.Loc("combat.onboarding_desc", rotationDisplayName)); // 首次浮层开关精简与自定义说明
        UiLayout.Placeholder(new Vector2(1f, 4f * scale));
        UiLayout.Divider();

        IslandButton.Metrics(IslandButtonKind.Primary, out _, out var footerPadY, out _);
        var footerHeight = ImGui.GetTextLineHeight() + footerPadY * 2f * scale;
        var bodyHeight = MathF.Max(80f * scale, ImGui.GetContentRegionAvail().Y - footerHeight - 16f * scale);
        using (var body = ImRaii.Child("##onboarding-body", new Vector2(0f, bodyHeight), false, UiScroll.Flags))
        {
            if (body)
            {
                using var scroll = UiScroll.Begin();
                for (var i = 0; i < controlsPane.Order.Count; i++)
                {
                    var key = controlsPane.Order[i];
                    using var scope = ImRaii.PushId($"onb-{key}");
                    var shown = !OverlayItemHelper.ContainsKey(controlsPane.Hidden, key);
                    var label = OverlayItemHelper.OverlayItemLabel(session, key, data);
                    var eyeColor = shown ? accent : UiColors.IslandGrip;
                    if (IslandButton.Icon("##eye", shown ? IslandGlyph.Eye : IslandGlyph.EyeOff, filled: false, label, sideLogical: 24f))
                    {
                        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, controlsPane.PaneKey, target => target with
                        {
                            Visible = !shown || target.Visible,
                            Hidden = !shown
                                ? OverlayItemHelper.WithoutKey(target.Hidden, key)
                                : OverlayItemHelper.WithKey(target.Hidden, key),
                        }));
                    }
                    UiTooltip.ForLast(shown ? App.Loc("combat.overlay_item_hide_tip") : App.Loc("combat.overlay_item_show_tip")); // 隐藏 / 显示此项

                    ImGui.SameLine(0f, 8f * scale);
                    ImGui.AlignTextToFramePadding();
                    using (UiColors.Push(ImGuiCol.Text, shown ? UiColors.TextPrimary : eyeColor))
                        UiText.Label(label);
                }
            }
        }

        UiLayout.Divider();
        UiLayout.Placeholder(new Vector2(1f, 2f * scale));
        if (IslandButton.Draw("##onboarding-done", App.Loc("combat.onboarding_done"), IslandButtonKind.Primary, accent)) // 保持当前设置
            onComplete();
        ImGui.SameLine(0f, 8f * scale);
        if (IslandButton.Draw("##onboarding-open-panels", App.Loc("combat.onboarding_open_panels"), IslandButtonKind.Bordered, accent)) // 打开自定义面板
            onOpenPanels();
    }
}
