using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine;

// 状态胶囊：常驻屏幕的一条小胶囊，一眼看出循环在不在跑（状态点 + 文字，不只靠颜色），
// 可暂停/继续、停止、切换主动攻击，或打开快捷面板与全部设置。
// 位置、显隐和精简模式由宿主统一保存，合入当前 OverlayLayout；没摆过时贴在屏幕顶部居中。它不受"鼠标穿透"影响，永远点得动。
// 三种状态各有不同的环绕光形态：运行是一颗长拖尾的光匀速转，暂停是两段短光慢转，停止是一段暗光更慢地转；
// 其中运行与暂停时外圈环绕光颜色随当前 ACR 主题色同步变化，停止时保持中性灰不变，状态圆点始终保留语义色。
// "快捷"面板是一扇自己管开合的浮出面板（IslandFlyout）：在里面显示 / 隐藏浮层、解锁位置都不会把它关掉。
// 精简模式：点最右侧的尖角切换自选内容与完整胶囊，宽度随可见项变化。
internal sealed partial class StatusCapsule
{
    internal const string WindowId = "###aeassist-status-capsule";
    internal const string QuickWindowId = "###aeassist-capsule-quick";
    private const string OpenerPopupId = "##aeassist-quick-opener";
    private const string TimelinePopupId = "##aeassist-quick-timeline";
    private const string DutyModePopupId = "##aeassist-quick-duty-mode";
    private const string PartyPositionPopupId = "##aeassist-quick-party-position";
    private static readonly CombatDutyMode[] DutyModes = [CombatDutyMode.Auto, CombatDutyMode.Casual, CombatDutyMode.HighEnd];
    internal static readonly System.Collections.Immutable.ImmutableArray<PartyPosition> AllPartyPositions =
    [
        PartyPosition.MT,
        PartyPosition.ST,
        PartyPosition.H1,
        PartyPosition.H2,
        PartyPosition.D1,
        PartyPosition.D2,
        PartyPosition.D3,
        PartyPosition.D4,
    ];

    // 以下尺寸取自设计稿（逻辑像素）：高 48 = 行高 32 + 上下各 8；左内边距 18 = 10 + 8；元素间距 12。
    private const float RowHeight = 32f;
    private const float Gap = 12f;
    private const float PaddingX = 10f;
    private const float PaddingY = 8f;
    private const float LeadInset = 8f;
    private const float Radius = 24f;
    private const float DotDiameter = 10f;
    private const float SeparatorHeight = 22f;
    private const float TopMargin = 24f;
    private const float PopupGap = 8f;
    private const float KeepVisible = 48f;

    // 快捷面板（精简减宽）：宽 410、内边距 16；每行内边距 9×10，行内右侧按钮间距 6；页脚与上一行隔 10。
    private const float QuickWidth = 410f;
    private const float QuickRowPadX = 10f;
    private const float QuickRowPadY = 9f;
    private const float QuickButtonGap = 6f;
    private const float QuickFooterGap = 10f;
    private const float OptionPopupPadding = 8f;
    private const string CapsuleContextPopupId = "##aeassist-capsule-ctx";

    private readonly ICombatRoutineService _combatRoutine;
    private readonly Func<OverlayLayout> _current;
    private readonly Func<OverlayLayout, bool> _apply;
    private readonly SettingsDrawer _drawer;
    private readonly ILocalization? _localization;
    private readonly HostWindowSwitchboard? _hostWindows;
    private readonly HudEditModeService? _hudEditMode;
    private readonly Action _drawQuick;
    private readonly Action _drawCapsuleContextMenu;
    private readonly Action _drawOpenerOptions;
    private readonly Action _drawTimelineOptions;
    private readonly Action _drawDutyModeOptions;
    private readonly Action _drawPartyPositionOptions;
    private PartyPosition _cachedQuickPosition;
    private bool _cachedQuickPositionIsOverride;
    private string? _cachedQuickPositionLang;
    private string? _cachedQuickPositionLabel;
    private readonly IslandFlyout _quick = new(QuickWindowId);
    private readonly ActivityCapsule _activity;
    private IRotationUiSession? _session;
    private Vector4 _accent;
    private bool _dragging;
    private Vector2 _dragStart;
    private CompactCapsuleItems _lastItems;
    private UiToastState _hideToast;

    public StatusCapsule(ICombatRoutineService combatRoutine, SettingsDrawer drawer, Func<OverlayLayout> current, Func<OverlayLayout, bool> apply, ILocalization? localization = null, HostWindowSwitchboard? hostWindows = null, HudEditModeService? hudEditMode = null, CompactCapsuleFrameState? compactState = null)
    {
        _combatRoutine = combatRoutine;
        _drawer = drawer;
        _current = current;
        _apply = apply;
        _localization = localization;
        _hostWindows = hostWindows;
        _hudEditMode = hudEditMode;
        _compactState = compactState;
        _drawQuick = DrawQuick;
        _drawCapsuleContextMenu = DrawCapsuleContextMenu;
        _drawOpenerOptions = DrawOpenerOptions;
        _drawTimelineOptions = DrawTimelineOptions;
        _drawDutyModeOptions = DrawDutyModeOptions;
        _drawPartyPositionOptions = DrawPartyPositionOptions;
        _activity = new ActivityCapsule(combatRoutine, localization);
    }

    private string? CurrentUiLanguage =>
        _localization?.CurrentLanguage ?? App.GetService<ILocalization>()?.CurrentLanguage;

    // 纯函数：某个状态的环绕光参数——走一圈的秒数、每段拖尾占周长的比例、几段光、亮度。
    // 状态越"不活跃"，光越短、越慢、越暗；暂停用两段对称的光，和运行、停止的一段区分开（不只靠颜色）。
    internal static (float PeriodSeconds, float TailFraction, int Comets, float Intensity) OrbitFor(CombatControlState state)
        => state switch
        {
            CombatControlState.Running => (2.6f, 0.30f, 1, 1f),
            CombatControlState.Paused => (5.2f, 0.10f, 2, 0.9f),
            _ => (9f, 0.12f, 1, 0.55f),
        };

    // 纯函数：外圈环绕光目标色——运行与暂停跟随当前 ACR 主题色，停止保持中性灰（停止状态颜色不变）。
    internal static Vector4 OrbitColorFor(CombatControlState state, Vector4 accent)
        => state == CombatControlState.Stopped ? UiColors.IslandStopped : accent;

    // 纯函数：快捷面板左上角的 X——默认与胶囊左对齐，放不下时往左挪到刚好留在视口里。
    internal static float QuickPanelX(float anchorX, float panelWidth, float viewportLeft, float viewportRight, float margin)
        => MathF.Max(viewportLeft + margin, MathF.Min(anchorX, viewportRight - margin - panelWidth));

    // 纯函数：把存档里的位置拉回主视口内，至少留出 keepVisible 那么宽/高的一块在屏幕里，换了分辨率也找得到。
    internal static Vector2 ClampToViewport(Vector2 position, Vector2 viewportPos, Vector2 viewportSize, float keepVisible)
        => new(
            Math.Clamp(position.X, viewportPos.X, viewportPos.X + MathF.Max(0f, viewportSize.X - keepVisible)),
            Math.Clamp(position.Y, viewportPos.Y, viewportPos.Y + MathF.Max(0f, viewportSize.Y - keepVisible)));

    // 纯函数：归一化状态胶囊缩放比例（0.7..1.5；非有限或 <= 0 回退默认 1.0）。
    internal static float NormalizeScale(float scale)
        => StatusCapsuleSettings.NormalizeScale(scale);

    // 纯函数：归一化状态胶囊背景不透明度（0.0..1.0；非有限回退默认 0.78，0 为合法全透明）。
    internal static float NormalizeBackgroundAlpha(float alpha)
        => StatusCapsuleSettings.NormalizeBackgroundAlpha(alpha);

    /// <summary>清空持有的会话引用并收起浮层（切换或卸载 ACR 时调用）。</summary>
    public void Reset()
    {
        _session = null;
        _dragging = false;
        _quick.Reset();
        _activity.Reset();
    }

    internal static bool CanDragCapsule(bool positionLocked, bool hudEditing) => hudEditing || !positionLocked;

    public void Draw(IRotationUiSession session, OverlayLayout layout, bool visible, string acrName)
    {
        if (!visible)
        {
            Reset();
            var nowMs = (long)(ImGui.GetTime() * 1000.0);
            if (_hideToast.IsVisible(nowMs))
            {
                var vp = ImGui.GetMainViewport();
                ImGui.SetNextWindowPos(new Vector2(vp.Pos.X + vp.Size.X * 0.5f, vp.Pos.Y + TopMargin * ImGuiHelpers.GlobalScale), ImGuiCond.Always, new Vector2(0.5f, 0f));
                var toastStyle = new IslandPanelStyle(UiGlass.SurfaceAlpha(1f, 0.92f), 12f, 12f, 6f, Border: UiColors.IslandBorder, Shadow: true);
                using var ts = IslandPanel.PushWindowStyle(toastStyle);
                using var tw = UiWindow.Begin("###aeassist-capsule-hidden-toast", IslandPanel.WindowFlags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings);
                if (tw.Visible)
                {
                    using (IslandPanel.Begin(toastStyle))
                        UiToast.DrawSameLine(ref _hideToast, nowMs);
                }
            }
            return;
        }

        _session = session;
        _accent = OverlayItemHelper.ToVector4(layout.AccentColor);
        if (DrawCapsule(layout, acrName, out var quickX))
        {
            // 先拷贝垫底矩形：后续绘制快捷面板或实时提示胶囊都会改写 IslandPanel 的静态 LastBacking*。
            var capsuleMin = IslandPanel.LastBackingMin;
            var capsuleMax = IslandPanel.LastBackingMax;
            // 快捷面板与设置面板都贴着胶囊展开：下方放得下就往下，放不下而上方更宽敞就往上。
            _drawer.SetAnchor(capsuleMin, capsuleMax);
            _quick.Draw(quickX, capsuleMin, capsuleMax, QuickWidth, _accent, _drawQuick, PopupGap);
            var suppressedByFlyout = _quick.IsOpen || _quick.Progress > 0.01f || _drawer.IsOpen || _drawer.Progress > 0.01f;
            _activity.Draw(layout, capsuleMin, capsuleMax, _accent, suppressedByFlyout);
        }
    }

    // 胶囊本体。返回 false 表示本帧没画出来；quickX 是快捷面板的左边缘。
    private Vector4 _shownStateColor;
    private bool _hasShownStateColor;
    private Vector4 _shownOrbitColor;
    private bool _hasShownOrbitColor;

    private bool DrawCapsule(OverlayLayout layout, string acrName, out float quickX)
    {
        quickX = 0f;
        var uiScale = ImGuiHelpers.GlobalScale;
        var capsuleScale = NormalizeScale(layout.CapsuleScale);
        var scale = uiScale * capsuleScale;
        var backgroundAlpha = NormalizeBackgroundAlpha(layout.CapsuleBackgroundAlpha);
        var isScaled = MathF.Abs(capsuleScale - 1f) >= 0.001f;
        var fontSize = isScaled ? ImGui.GetFontSize() * capsuleScale : 0f;
        var iconSide = IslandButton.IconSide * capsuleScale;

        // 拖动期间位置由拖动本身决定；其余时候以存档为准，没摆过就贴屏幕顶部居中。
        if (!_dragging)
        {
            var viewport = ImGui.GetMainViewport();
            if (layout.CapsuleX is { } x && layout.CapsuleY is { } y)
            {
                var saved = new Vector2(x, y);
                ImGui.SetNextWindowPos(
                    UiWindow.KeepInViewport
                        ? ClampToViewport(saved, viewport.Pos, viewport.Size, KeepVisible * scale)
                        : saved,
                    ImGuiCond.Always);
            }
            else
            {
                ImGui.SetNextWindowPos(
                    new Vector2(viewport.Pos.X + viewport.Size.X * 0.5f, viewport.Pos.Y + TopMargin * uiScale),
                    ImGuiCond.Always,
                    new Vector2(0.5f, 0f));
            }
        }

        // 胶囊刚出现（开插件、从隐藏恢复）时淡入。
        using var appear = UiLayout.WithAlpha(MathF.Max(0.02f, UiAnim.Enter(0xAE00CA95u, UiAnim.EnterSeconds)));
        var borderColor = backgroundAlpha > 0f
            ? UiColors.IslandBorder with { W = UiColors.IslandBorder.W * backgroundAlpha }
            : (Vector4?)null;
        // IslandPanel 内部会再乘一次 GlobalScale，因此这里只传乘 capsuleScale 后的逻辑像素。
        var style = new IslandPanelStyle(
            backgroundAlpha,
            Radius * capsuleScale,
            PaddingX * capsuleScale,
            PaddingY * capsuleScale,
            Border: borderColor,
            Shadow: backgroundAlpha > 0f);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        using var spacing = UiLayout.WithItemSpacing(new Vector2(Gap * scale, 0f));
        using var window = UiWindow.Begin(
            WindowId,
            IslandPanel.WindowFlags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoSavedSettings);
        if (!window.Visible)
            return false;

        var state = SegmentedStateBar.MapState(_combatRoutine.IsEnabled, _combatRoutine.IsPaused, _combatRoutine.IsStopped);
        var running = state == CombatControlState.Running;
        string stateText;
        Vector4 stateColor;
        switch (state)
        {
            case CombatControlState.Running:
                stateText = App.Loc("combat.capsule_running"); // 运行中
                stateColor = UiColors.IslandRunning;
                break;
            case CombatControlState.Paused:
                stateText = App.Loc("combat.capsule_paused"); // 已暂停
                stateColor = UiColors.IslandPaused;
                break;
            default:
                stateText = App.Loc("combat.capsule_stopped"); // 已停止
                stateColor = UiColors.IslandStopped;
                break;
        }

        // 状态或主题色一变：状态点保持三态语义色渐变，外圈环绕光颜色平滑过渡到目标色（运行/暂停随 ACR 主题色，停止保持灰），状态文字淡入。
        var stateSwitch = UiAnim.Switch(ImGui.GetID("##capsule-state"), (int)state, UiAnim.BounceSeconds);
        var colorLerp = Math.Clamp(ImGui.GetIO().DeltaTime / UiAnim.StateSeconds, 0f, 1f);
        _shownStateColor = _hasShownStateColor
            ? Vector4.Lerp(_shownStateColor, stateColor, colorLerp)
            : stateColor;
        _hasShownStateColor = true;
        stateColor = _shownStateColor;

        var targetOrbitColor = OrbitColorFor(state, _accent);
        _shownOrbitColor = _hasShownOrbitColor
            ? Vector4.Lerp(_shownOrbitColor, targetOrbitColor, colorLerp)
            : targetOrbitColor;
        _hasShownOrbitColor = true;

        var row = RowHeight * scale;
        var time = ImGui.GetTime();
        var drawList = ImGui.GetWindowDrawList();
        using (IslandPanel.Begin(style))
        {
            UiLayout.Placeholder(new Vector2(LeadInset * scale, row));
            ImGui.SameLine(0f, 0f);

            var compact = layout.CapsuleCompact;
            var items = layout.VisibleCapsuleItems;
            CloseHiddenPanels(items);
            var animId = ImGui.GetID("##capsule-part");

            // 文字隐藏后仍能通过形状辨别状态，不必只靠颜色。图标和文字都可拖动。
            if ((items & CompactCapsuleItems.StatusText) != 0)
            {
                UiLayout.Placeholder(new Vector2(DotDiameter * scale, row));
                UiFx.DrawStatusDot(drawList, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, DotDiameter * 0.5f * scale, stateColor, time, running);
            }
            else
            {
                var glyph = running ? IslandGlyph.Play : state == CombatControlState.Paused ? IslandGlyph.Pause : IslandGlyph.Stop;
                UiLayout.Placeholder(new Vector2(14f * scale, row));
                IslandButton.DrawGlyphIcon(drawList, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, 14f * scale, glyph, ImGui.GetColorU32(stateColor));
                UiTooltip.ForLast(stateText);
            }

            if (Show(CompactCapsuleItems.StatusText, stateText))
            {
                RowText(drawList, stateText, UiColors.IslandText with { W = 0.25f + 0.75f * stateSwitch }, row, fontSize);
                if (compact && ImGui.IsItemHovered())
                    UiTooltip.ForLast(App.Loc("combat.capsule_compact_tip", acrName, CurrentOpenerLabel())); // {0}\n起手：{1}
            }

            var nameWidth = compact ? MathF.Min(150f * scale, ImGui.GetMainViewport().Size.X * 0.22f) : float.PositiveInfinity;
            if (Show(CompactCapsuleItems.AcrName, acrName, nameWidth))
            {
                RowText(drawList, acrName, UiColors.IslandGrip with { W = MathF.Max(0.02f, UiAnim.Enter(ImGui.GetID("##capsule-name-fade"))) }, row, fontSize, nameWidth);
                if (compact && ImGui.IsItemHovered())
                    UiTooltip.ForLast(App.Loc("combat.capsule_compact_tip", acrName, CurrentOpenerLabel())); // {0}\n起手：{1}
            }

            if (Show(CompactCapsuleItems.Toggle | CompactCapsuleItems.Stop | CompactCapsuleItems.ProactiveAttack))
                Separator(drawList, row, scale);

            if (Show(CompactCapsuleItems.Toggle))
            {
                var toggleLabel = running
                    ? App.Loc("combat.state_pause")      // 暂停
                    : App.Loc("combat.capsule_resume");  // 继续运行
                if (IslandButton.Icon("##capsule-toggle", running ? IslandGlyph.Pause : IslandGlyph.Play, filled: true, toggleLabel,
                        sideLogical: iconSide, hoverColor: running ? UiColors.IslandPaused : UiColors.IslandRunning))
                    RotationPanel.ApplyControlState(_combatRoutine, running ? CombatControlState.Paused : CombatControlState.Running);
                UiTooltip.ForLast(toggleLabel);
            }

            if (Show(CompactCapsuleItems.Stop))
            {
                var stopLabel = App.Loc("combat.state_stop"); // 停止
                if (IslandButton.Icon("##capsule-stop", IslandGlyph.Stop, filled: false, stopLabel, enabled: state != CombatControlState.Stopped, sideLogical: iconSide, hoverColor: UiColors.Error))
                    RotationPanel.ApplyControlState(_combatRoutine, CombatControlState.Stopped);
                UiTooltip.ForLast(stopLabel);
            }

            var allowAttack = _combatRoutine.IsProactiveAttackEnabled;
            var attackLabel = allowAttack
                ? App.Loc("combat.capsule_attack_short_on")  // 主动:开
                : App.Loc("combat.capsule_attack_short_off"); // 主动:关
            if (Show(CompactCapsuleItems.ProactiveAttack, attackLabel))
            {
                if (IslandButton.Draw("##capsule-proactive-attack", attackLabel, IslandButtonKind.Tab, _accent, isOn: allowAttack, rowHeight: row, contentScale: capsuleScale))
                    _combatRoutine.IsProactiveAttackEnabled = !allowAttack;
                UiTooltip.ForLast(App.Loc("combat.proactive_attack_hint")); // 主动攻击仅在调度运行时生效
            }

            if (compact && _compactState is not null)
                DrawCompactFields(drawList, _compactState, row, scale, capsuleScale, fontSize);

            if (Show(CompactCapsuleItems.Quick | CompactCapsuleItems.Settings))
                Separator(drawList, row, scale);

            var quickLabel = App.Loc("combat.capsule_quick"); // 快捷
            if (Show(CompactCapsuleItems.Quick, quickLabel))
            {
                if (IslandButton.Draw("##capsule-quick", quickLabel, IslandButtonKind.Chip, _accent, isOn: _quick.IsOpen, chevron: true, rowHeight: row, chevronTurn: _quick.Progress, contentScale: capsuleScale))
                {
                    _quick.Toggle();
                    if (_quick.IsOpen)
                        _drawer.Close();
                }
            }

            if (Show(CompactCapsuleItems.Settings))
            {
                var settingsLabel = App.Loc("combat.capsule_all_settings"); // 全部设置
                if (IslandButton.Icon("##capsule-settings", IslandGlyph.Menu, filled: false, settingsLabel, sideLogical: iconSide))
                {
                    _drawer.Toggle();
                    if (_drawer.IsOpen)
                        _quick.Close();
                }
                UiTooltip.ForLast(settingsLabel);
            }

            // 各项分开收放。过渡期只占位，不接受点击；收起后连同间距一起移除。
            bool Show(CompactCapsuleItems part, string? text = null, float limit = float.PositiveInfinity)
            {
                var visible = (items & part) != 0;
                var progress = UiAnim.Toggle(animId ^ (uint)part, visible, UiAnim.EnterSeconds);
                if (visible && progress >= 1f)
                {
                    UiLayout.SameLine();
                    return true;
                }
                if (progress > 0f)
                {
                    var width = TransitionWidth(part, text, fontSize, scale);
                    UiLayout.SameLine(0f, Gap * scale * progress);
                    UiLayout.Placeholder(new Vector2(MathF.Floor(MathF.Min(width, limit) * progress), row));
                }
                return false;
            }

            // 展开入口始终保留，即使精简模式不显示任何可选内容。
            ImGui.SameLine();
            var foldLabel = layout.CapsuleCompactHidesOverlays
                ? (compact
                    ? App.Loc("combat.capsule_expand_with_overlays")    // 展开胶囊并恢复浮层
                    : App.Loc("combat.capsule_collapse_with_overlays")) // 收成精简模式（隐藏其他浮层）
                : (compact
                    ? App.Loc("combat.capsule_expand")                  // 展开胶囊
                    : App.Loc("combat.capsule_collapse"));              // 收成精简模式
            if (IslandButton.Icon("##capsule-fold", compact ? IslandGlyph.ChevronRight : IslandGlyph.ChevronLeft, filled: false, foldLabel, sideLogical: iconSide))
            {
                _apply(OverlayLayoutEdit.SetCapsuleCompact(_current(), !compact));
                if (!compact)
                {
                    _quick.Close();
                    _drawer.Close();
                }
            }

            UiTooltip.ForLast(foldLabel);
        }

        var backingMin = IslandPanel.LastBackingMin;
        var backingMax = IslandPanel.LastBackingMax;

        var hudEditing = _hudEditMode?.IsActive == true;
        // 环绕光：沿胶囊整圈描边匀速转（HUD 编辑态显示高亮虚线框）。
        var orbit = OrbitFor(state);
        using (ClipRectScope.FullScreen(drawList))
        {
            if (hudEditing)
                UiFx.AddDashedRoundedRect(drawList, backingMin - new Vector2(2f * scale), backingMax + new Vector2(2f * scale), Radius * scale + 2f * scale, ImGui.GetColorU32(_accent), 6f * scale, 4f * scale, MathF.Max(1.5f, 1.8f * scale), (float)(time * 24.0 % 10.0) * scale);
            else
                UiFx.DrawOrbit(drawList, backingMin, backingMax, Radius * scale, _shownOrbitColor, time, orbit.PeriodSeconds, orbit.TailFraction, orbit.Comets, orbit.Intensity * (0.2f + 0.8f * stateSwitch));
        }

        // 右键胶囊任意位置弹出快捷菜单。
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && ImGui.IsMouseClicked(ImGuiMouseButton.Right)
            && ImGui.IsMouseHoveringRect(backingMin, backingMax))
        {
            IslandPanel.OpenPopup(CapsuleContextPopupId);
        }
        IslandPanel.Popup(CapsuleContextPopupId, ImGui.GetMousePos(), _drawCapsuleContextMenu, paddingLogical: OptionPopupPadding);

        var mainViewport = ImGui.GetMainViewport();
        quickX = MathF.Floor(QuickPanelX(backingMin.X, QuickWidth * uiScale, mainViewport.Pos.X, mainViewport.Pos.X + mainViewport.Size.X, PopupGap * uiScale));

        if (!CanDragCapsule(layout.CapsulePositionLocked, hudEditing))
        {
            _dragging = false;
        }
        else
        {
            var dragging = IslandPanel.DragSurface("##capsule-drag", out var released);
            if (dragging && !_dragging)
                _dragStart = ImGui.GetWindowPos();
            if (released)
            {
                var position = ImGui.GetWindowPos();
                if (_hudEditMode is { IsActive: true })
                    position = _hudEditMode.Snap(position, scale);
                if (position != _dragStart && float.IsFinite(position.X) && float.IsFinite(position.Y))
                {
                    var clamped = ClampToViewport(position, mainViewport.Pos, mainViewport.Size, KeepVisible * scale);
                    _apply(OverlayLayoutEdit.SetCapsulePosition(_current(), clamped.X, clamped.Y));
                }
            }

            _dragging = dragging;
        }
        return true;
    }

    // 仅在按钮从显示变为隐藏时关闭面板。全关状态下仍可通过右键菜单打开当前 ACR 设置。
    private void CloseHiddenPanels(CompactCapsuleItems items)
    {
        var removed = _lastItems & ~items;
        if ((removed & CompactCapsuleItems.Quick) != 0)
            _quick.Reset();
        if ((removed & CompactCapsuleItems.Settings) != 0)
            _drawer.Close();
        _lastItems = items;
    }

    private static float TransitionWidth(CompactCapsuleItems part, string? text, float fontSize, float scale)
    {
        if (text is null)
            return part is CompactCapsuleItems.Toggle or CompactCapsuleItems.Stop or CompactCapsuleItems.Settings
                ? IslandButton.IconSide * scale
                : MathF.Max(1f, scale); // 成组的标记代表组前分隔线
        var size = MeasureTextSize(text, fontSize);
        return part switch
        {
            CompactCapsuleItems.Quick => IslandButton.ComputeSize(size, IslandButtonKind.Chip, true, scale).X,
            CompactCapsuleItems.ProactiveAttack => IslandButton.ComputeSize(size, IslandButtonKind.Tab, false, scale).X,
            _ => size.X,
        };
    }

    private void DrawCapsuleContextMenu()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, 4f * scale));
        var view = _current();
        if (_hostWindows is { CanOpenMain: true } main)
        {
            if (UiSelect.Selectable(App.Loc(main.IsMainOpen ? "combat.drawer_close_main_tip" : "combat.drawer_open_main_tip"), false)) // 关闭 / 打开主界面
                main.ToggleMain();
        }
        if (UiSelect.Selectable(App.Loc("combat.capsule_ctx_acr_settings"), false)) // 当前 ACR 设置
        {
            _drawer.Open();
            _quick.Close();
        }
        if (_hudEditMode is not null)
        {
            if (UiSelect.Selectable(App.Loc(_hudEditMode.IsActive ? "hud_edit.done" : "hud_edit.enter"), _hudEditMode.IsActive)) // 完成并锁定 / HUD 布局编辑
                _hudEditMode.Toggle();
        }
        UiLayout.Divider();
        if (UiSelect.Selectable(App.Loc(view.CapsuleCompact ? "combat.capsule_expand" : "combat.capsule_collapse"), view.CapsuleCompact)) // 展开 / 精简模式
        {
            _apply(OverlayLayoutEdit.SetCapsuleCompact(view, !view.CapsuleCompact));
            if (!view.CapsuleCompact)
            {
                _quick.Close();
                _drawer.Close();
            }
        }
        if (UiSelect.Selectable(App.Loc("combat.capsule_hide"), false)) // 隐藏状态胶囊
        {
            _apply(OverlayLayoutEdit.SetCapsuleVisible(view, false));
            _quick.Close();
            _hideToast.Show(App.Loc("combat.capsule_hidden_tip"), (long)(ImGui.GetTime() * 1000.0)); // 已隐藏状态胶囊，输入 /ae 可打开主界面恢复
        }
    }

    // 快捷面板：起手、当前时间轴、浮层的显隐与锁定，以及进入全部设置。只在展开时绘制。
    // 每行都是"标题在左、控件靠右"；起手一行只在 ACR 声明了名为 opener 的下拉项时出现。
    private void DrawQuick()
    {
        if (_session is not { } session)
            return;

        var view = session.OverlayLayout;
        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(QuickButtonGap * scale, 0f));
        var drawList = ImGui.GetWindowDrawList();
        IslandButton.Metrics(IslandButtonKind.Select, out _, out var padY, out _);
        var buttonHeight = ImGui.GetTextLineHeight() + padY * 2f * scale;
        var row = buttonHeight + QuickRowPadY * 2f * scale;
        var left = ImGui.GetCursorPosX() + QuickRowPadX * scale;
        var right = ImGui.GetContentRegionMax().X - QuickRowPadX * scale;

        if (SettingRows.FindOpener(session.Definition, out var openerIsSetting) is { } opener)
        {
            var read = (openerIsSetting ? session.Snapshot.Settings : session.Snapshot.Controls).Read(opener.Key, SettingValueKind.OptionKey);
            var current = read.Kind == SettingReadStatus.Found
                ? OptionLabel(opener, read.Value.Text)
                : App.Loc("combat.none"); // 无
            ImGui.SetCursorPosX(left);
            RowText(drawList, App.Loc("combat.capsule_opener"), UiColors.IslandText, row); // 起手
            DrawSelectButton("##quick-opener", current, OpenerPopupId, _drawOpenerOptions, right, row, buttonHeight, enabled: true, scale);
        }

        var candidates = _combatRoutine.TimelineCandidates;
        var candidateEntries = _combatRoutine.TimelineCandidateEntries;
        var status = _combatRoutine.TimelineStatus;
        var activeTimeline = status.GetDisplayName(CurrentUiLanguage) ?? status.ActiveName ?? _combatRoutine.ActiveTimelineName;
        var hasCandidates = candidateEntries.Count > 0 || candidates.Count > 0;
        ImGui.SetCursorPosX(left);
        RowText(drawList, App.Loc("combat.capsule_timeline"), UiColors.IslandText, row); // 当前时间轴
        DrawSelectButton(
            "##quick-timeline",
            activeTimeline ?? App.Loc("combat.capsule_timeline_none"), // 未选择
            TimelinePopupId,
            _drawTimelineOptions,
            right,
            row,
            buttonHeight,
            enabled: hasCandidates,
            scale);
        if (!hasCandidates)
            UiTooltip.ForLast(App.Loc("combat.capsule_timeline_empty")); // 这里没有可用的时间轴

        var dutyMode = _combatRoutine.DutyMode;
        var isHighEndDuty = dutyMode == CombatDutyMode.Auto
            && _combatRoutine.Snapshot?.LastFrame.Encounter.IsHighEndDuty == true;
        ImGui.SetCursorPosX(left);
        RowText(drawList, App.Loc("combat.duty_mode.label"), UiColors.IslandText, row); // 副本模式
        DrawSelectButton(
            "##quick-duty-mode",
            DutyModeQuickLabel(dutyMode, isHighEndDuty),
            DutyModePopupId,
            _drawDutyModeOptions,
            right,
            row,
            buttonHeight,
            enabled: true,
            scale,
            App.Loc("combat.duty_mode.tip")); // 自动：根据当前副本自动识别高难或日常（含木人讨伐歼灭战）。日常 / 高难：强制覆盖副本战斗模式。

        var partyPos = _combatRoutine.PartyPosition;
        var partyPosIsOverride = _combatRoutine.PartyPositionOverride.HasValue;
        ImGui.SetCursorPosX(left);
        RowText(drawList, App.Loc("combat.party_position.label"), UiColors.IslandText, row); // 队内位置
        DrawSelectButton(
            "##quick-party-position",
            CachedPartyPositionQuickLabel(partyPos, partyPosIsOverride, CurrentUiLanguage),
            PartyPositionPopupId,
            _drawPartyPositionOptions,
            right,
            row,
            buttonHeight,
            enabled: true,
            scale,
            App.Loc("combat.party_position.tip")); // 为当前场次指定队内站位（MT..D4），允许战斗中临时切换。

        // 浮层按钮能放下时整组靠右，放不下时按按钮换行。
        // 联动暂隐期间保留原有显隐和锁定偏好，用户可在本面板直接解除联动。
        var suppressed = RotationOverlayRenderer.ShouldSuppressOverlays(view);
        var suppressedTip = suppressed ? App.Loc("combat.capsule_overlays_suppressed_tip") : string.Empty; // 关闭「隐藏其他浮层」或展开胶囊后即可调整。
        var hotkeysLabel = App.Loc("combat.capsule_pane_hotkeys"); // 热键面板
        var controlsLabel = App.Loc("combat.launcher_controls"); // 开关面板
        // "调整位置"是一个开关：开着 = 浮层解锁、按住空白处或边缘即可拖动（里面的开关和热键仍可正常点击）；关掉 = 锁定。
        var anyUnlocked = OverlayLayoutEdit.AnyPaneUnlocked(view);
        var lockLabel = App.Loc("combat.capsule_adjust"); // 调整位置
        var panes = session.Panes;
        var lockWidth = IslandButton.Measure(lockLabel, IslandButtonKind.Check).X;
        var hotkeysWidth = IslandButton.Measure(hotkeysLabel, IslandButtonKind.Check).X;
        var controlsWidth = IslandButton.Measure(controlsLabel, IslandButtonKind.Check).X;
        var groupWidth = lockWidth;
        for (var index = 0; index < panes.Count; index++)
        {
            if (FindPane(view, panes[index].Key) is null)
                continue;
            groupWidth += (panes[index].Kind == OverlayPaneKind.Hotkeys ? hotkeysWidth : controlsWidth) + QuickButtonGap * scale;
        }

        ImGui.SetCursorPosX(left);
        RowText(drawList, App.Loc("combat.capsule_panes"), UiColors.IslandText, row); // 浮层
        // 热键面板排在前面（与设计稿一致），其余面板按声明顺序跟在后面。
        for (var pass = 0; pass < 2; pass++)
        {
            for (var index = 0; index < panes.Count; index++)
            {
                var pane = panes[index];
                var isHotkeys = pane.Kind == OverlayPaneKind.Hotkeys;
                if (isHotkeys != (pass == 0) || FindPane(view, pane.Key) is not { } paneLayout)
                    continue;

                using var id = ImRaii.PushId(index);
                var width = isHotkeys ? hotkeysWidth : controlsWidth;
                PlaceQuickButton(right, width, groupWidth);
                if (IslandButton.Draw("##quick-pane", isHotkeys ? hotkeysLabel : controlsLabel, IslandButtonKind.Check, _accent,
                        isOn: paneLayout.Visible, rowHeight: row, enabled: !suppressed))
                    _apply(OverlayLayoutEdit.Update(_current(), pane.Key, static p => p with { Visible = !p.Visible }));
                if (suppressed)
                    UiTooltip.ForLast(suppressedTip, allowWhenDisabled: true);
                groupWidth -= width + QuickButtonGap * scale;
            }
        }

        PlaceQuickButton(right, lockWidth);
        if (IslandButton.Draw("##quick-lock", lockLabel, IslandButtonKind.Check, _accent, isOn: anyUnlocked, rowHeight: row, enabled: !suppressed))
            _apply(OverlayLayoutEdit.SetAllLocked(_current(), anyUnlocked));
        UiTooltip.ForLast(suppressed ? suppressedTip : App.Loc("combat.capsule_adjust_tip"), allowWhenDisabled: suppressed); // 开启后拖动浮层空白处或边缘即可移动位置，摆好后关闭。

        if (_hudEditMode is not null)
        {
            ImGui.SetCursorPosX(left);
            RowText(drawList, App.Loc("hud_edit.title"), UiColors.IslandText, row); // HUD 布局编辑
            var editLabel = App.Loc(_hudEditMode.IsActive ? "hud_edit.done" : "hud_edit.enter");
            PlaceQuickButton(right, IslandButton.Measure(editLabel, IslandButtonKind.Bordered).X);
            if (IslandButton.Draw("##quick-hud-edit", editLabel, IslandButtonKind.Bordered, _accent, isOn: _hudEditMode.IsActive, rowHeight: row))
            {
                _hudEditMode.Toggle();
                _quick.Close();
            }
        }

        var compactHideLabel = App.Loc("combat.capsule_compact_hide_overlays"); // 隐藏其他浮层
        var compactHideWidth = IslandButton.Measure(compactHideLabel, IslandButtonKind.Check).X;
        ImGui.SetCursorPosX(left);
        RowText(drawList, App.Loc("combat.capsule_compact_mode"), UiColors.IslandText, row); // 精简模式
        PlaceQuickButton(right, compactHideWidth);
        if (IslandButton.Draw("##quick-compact-hide", compactHideLabel, IslandButtonKind.Check, _accent, isOn: view.CapsuleCompactHidesOverlays, rowHeight: row))
            _apply(OverlayLayoutEdit.SetCapsuleCompactHidesOverlays(_current(), !view.CapsuleCompactHidesOverlays));
        UiTooltip.ForLast(App.Loc("combat.capsule_compact_hide_overlays_tip")); // 收成精简模式时一并隐藏其他浮层与独立面板，展开后恢复。

        // 页脚：左边是"隐藏状态胶囊"，右边是进入全部设置的主按钮。
        UiLayout.Placeholder(new Vector2(1f, QuickFooterGap * scale));
        IslandButton.Metrics(IslandButtonKind.Primary, out _, out var primaryPadY, out _);
        var footerRow = ImGui.GetTextLineHeight() + primaryPadY * 2f * scale;
        ImGui.SetCursorPosX(left);
        if (IslandButton.Draw("##quick-hide", App.Loc("combat.capsule_hide"), IslandButtonKind.Ghost, _accent, rowHeight: footerRow)) // 隐藏状态胶囊
        {
            _apply(OverlayLayoutEdit.SetCapsuleVisible(_current(), false));
            _quick.Close();
            _hideToast.Show(App.Loc("combat.capsule_hidden_tip"), (long)(ImGui.GetTime() * 1000.0)); // 已隐藏状态胶囊，输入 /ae 可打开主界面恢复
        }

        var settingsLabel = App.Loc("combat.capsule_all_settings"); // 全部设置
        PlaceQuickButton(right, IslandButton.Measure(settingsLabel, IslandButtonKind.Primary).X);
        if (IslandButton.Draw("##quick-settings", settingsLabel, IslandButtonKind.Primary, _accent))
        {
            _drawer.Open();
            _quick.Close();
        }
    }

    private static void PlaceQuickButton(float right, float width, float groupWidth = 0f)
    {
        var next = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + ImGui.GetStyle().ItemSpacing.X;
        var start = right - MathF.Max(width, groupWidth);
        if (next + width <= right)
            ImGui.SameLine(MathF.Max(next, start), 0f);
        else
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + QuickRowPadX * ImGuiHelpers.GlobalScale, start));
    }

    // 行右侧的下拉按钮：靠右对齐，超长文案自动中间省略并在悬停时显示完整文字。
    private void DrawSelectButton(string id, string label, string popupId, Action drawOptions, float right, float row, float buttonHeight, bool enabled, float scale, string? tooltip = null)
    {
        var display = UiText.MiddleEllipsis(label, 24);
        var size = IslandButton.Measure(display, IslandButtonKind.Select, chevron: true);
        var width = MathF.Min(size.X, right - ImGui.GetCursorPosX() - QuickRowPadX * scale);
        PlaceQuickButton(right, width);
        if (IslandButton.Draw(id, display, IslandButtonKind.Select, _accent, chevron: true, rowHeight: row, enabled: enabled, contentScale: width / size.X))
            IslandPanel.OpenPopup(popupId);
        if (!string.Equals(display, label, StringComparison.Ordinal))
            UiTooltip.ForLast(string.IsNullOrEmpty(tooltip) ? label : $"{label}\n{tooltip}");
        else if (!string.IsNullOrEmpty(tooltip))
            UiTooltip.ForLast(tooltip);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var below = new Vector2(min.X, MathF.Floor(max.Y - (row - buttonHeight) * 0.5f + 4f * scale));
        IslandPanel.Popup(popupId, below, drawOptions, paddingLogical: OptionPopupPadding);
    }

    private string CurrentOpenerLabel()
    {
        if (_session is not { } session || SettingRows.FindOpener(session.Definition, out var isSetting) is not { } opener)
            return App.Loc("combat.none"); // 无
        var read = (isSetting ? session.Snapshot.Settings : session.Snapshot.Controls).Read(opener.Key, SettingValueKind.OptionKey);
        return read.Kind == SettingReadStatus.Found ? OptionLabel(opener, read.Value.Text) : App.Loc("combat.none"); // 无
    }

    private void DrawOpenerOptions()
    {
        if (_session is not { } session || SettingRows.FindOpener(session.Definition, out var isSetting) is not { } opener)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, 4f * scale));
        var read = (isSetting ? session.Snapshot.Settings : session.Snapshot.Controls).Read(opener.Key, SettingValueKind.OptionKey);
        var current = read.Kind == SettingReadStatus.Found ? read.Value.Text : null;
        for (var index = 0; index < opener.Options.Count; index++)
        {
            var option = opener.Options[index];
            if (!UiSelect.Selectable(AcrComponentRenderer.LocalizeLabel(option.LabelKey), string.Equals(option.Key, current, StringComparison.Ordinal)))
                continue;
            var value = SettingValue.FromOptionKey(option.Key);
            if (isSetting)
                session.SetSetting(opener.Key, value);
            else
                session.SetControl(opener.Key, value);
        }
    }

    private void DrawTimelineOptions()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, 4f * scale));
        var lang = CurrentUiLanguage;
        var candidateEntries = _combatRoutine.TimelineCandidateEntries;
        var active = _combatRoutine.TimelineStatus.ActiveName ?? _combatRoutine.ActiveTimelineName;
        if (candidateEntries.Count > 0)
        {
            for (var index = 0; index < candidateEntries.Count; index++)
            {
                var candidate = candidateEntries[index];
                using var id = ImRaii.PushId(index);
                if (UiSelect.Selectable(candidate.GetDisplayName(lang), string.Equals(candidate.Name, active, StringComparison.Ordinal)))
                    _combatRoutine.SelectTimeline(candidate.Name);
            }
            return;
        }

        var candidates = _combatRoutine.TimelineCandidates;
        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            using var id = ImRaii.PushId(index);
            if (UiSelect.Selectable(candidate, string.Equals(candidate, active, StringComparison.Ordinal)))
                _combatRoutine.SelectTimeline(candidate);
        }
    }

    internal static string DutyModeOptionKey(CombatDutyMode mode) => mode switch
    {
        CombatDutyMode.Casual => "combat.duty_mode.casual",
        CombatDutyMode.HighEnd => "combat.duty_mode.high_end",
        _ => "combat.duty_mode.auto",
    };

    internal static string DutyModeQuickKey(CombatDutyMode mode, bool isHighEndDuty) => mode switch
    {
        CombatDutyMode.Casual => "combat.duty_mode.casual",
        CombatDutyMode.HighEnd => "combat.duty_mode.high_end",
        _ => isHighEndDuty ? "combat.duty_mode.auto_high_end" : "combat.duty_mode.auto_casual",
    };

    internal static string DutyModeOptionLabel(CombatDutyMode mode) => App.Loc(DutyModeOptionKey(mode)); // 自动 / 日常 / 高难

    private static string DutyModeQuickLabel(CombatDutyMode mode, bool isHighEndDuty)
        => App.Loc(DutyModeQuickKey(mode, isHighEndDuty)); // 自动 (高难) / 自动 (日常) / 日常 / 高难

    private void DrawDutyModeOptions()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, 4f * scale));
        var current = _combatRoutine.DutyMode;
        for (var index = 0; index < DutyModes.Length; index++)
        {
            var mode = DutyModes[index];
            if (UiSelect.Selectable(DutyModeOptionLabel(mode), mode == current))
                _combatRoutine.DutyMode = mode;
        }
    }

    internal static string PartyPositionCodeLabel(PartyPosition position)
        => position != PartyPosition.None
            ? position.ToShortCode()
            : App.Loc("combat.party_position.none"); // 未指定

    internal static string PartyPositionQuickLabel(PartyPosition effective, bool isOverride)
    {
        var code = PartyPositionCodeLabel(effective);
        return isOverride
            ? App.Loc("combat.party_position.override_quick", code) // {0} (临时)
            : App.Loc("combat.party_position.default_quick", code); // 默认 ({0})
    }

    internal static string PartyPositionDefaultOptionLabel(PartyPosition preferred)
        => App.Loc("combat.party_position.default_option", PartyPositionCodeLabel(preferred)); // 跟随职业偏好 ({0})

    private string CachedPartyPositionQuickLabel(PartyPosition effective, bool isOverride, string? lang)
    {
        if (_cachedQuickPositionLabel is not null
            && _cachedQuickPosition == effective
            && _cachedQuickPositionIsOverride == isOverride
            && string.Equals(_cachedQuickPositionLang, lang, StringComparison.Ordinal))
        {
            return _cachedQuickPositionLabel;
        }

        _cachedQuickPosition = effective;
        _cachedQuickPositionIsOverride = isOverride;
        _cachedQuickPositionLang = lang;
        _cachedQuickPositionLabel = PartyPositionQuickLabel(effective, isOverride);
        return _cachedQuickPositionLabel;
    }

    private void DrawPartyPositionOptions()
    {
        var scale = ImGuiHelpers.GlobalScale;
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, 4f * scale));
        var currentOverride = _combatRoutine.PartyPositionOverride;
        var currentJob = _combatRoutine.Snapshot?.LastFrame.Player.JobId;
        var preferred = currentJob is { } job
            ? _combatRoutine.GetPreferredPartyPosition(job)
            : _combatRoutine.PartyPosition;

        if (UiSelect.Selectable(PartyPositionDefaultOptionLabel(preferred), currentOverride is null))
            _combatRoutine.PartyPositionOverride = null;

        UiLayout.Divider();
        for (var index = 0; index < AllPartyPositions.Length; index++)
        {
            var position = AllPartyPositions[index];
            using var id = ImRaii.PushId(index);
            if (UiSelect.Selectable(position.ToShortCode(), currentOverride == position))
                _combatRoutine.PartyPositionOverride = position;
        }
    }

    private static string OptionLabel(UiControl definition, string? key)
    {
        for (var index = 0; index < definition.Options.Count; index++)
        {
            if (string.Equals(definition.Options[index].Key, key, StringComparison.Ordinal))
                return AcrComponentRenderer.LocalizeLabel(definition.Options[index].LabelKey);
        }

        return key ?? string.Empty;
    }
    private static OverlayPaneLayout? FindPane(OverlayLayout layout, string key)
    {
        for (var index = 0; index < layout.Panes.Count; index++)
            if (string.Equals(layout.Panes[index].PaneKey, key, StringComparison.Ordinal))
                return layout.Panes[index];
        return null;
    }

    private static Vector2 MeasureTextSize(string text, float fontSize)
        => fontSize > 0f ? UiFont.MeasureScaled(text, fontSize) : ImGui.CalcTextSize(text);

    // 在一行里垂直居中画一段文字；坐标取整到像素，免得发虚。
    private static void RowText(ImDrawListPtr drawList, string text, Vector4 color, float rowHeight, float fontSize = 0f, float maxWidth = float.PositiveInfinity)
    {
        var size = MeasureTextSize(text, fontSize);
        UiLayout.Placeholder(new Vector2(MathF.Min(size.X, maxWidth), rowHeight));
        var min = ImGui.GetItemRectMin();
        using var clip = size.X > maxWidth ? new ClipRectScope(drawList, min, ImGui.GetItemRectMax()) : default;
        var position = new Vector2(MathF.Floor(min.X), MathF.Floor(min.Y + (rowHeight - size.Y) * 0.5f));
        var ink = ImGui.GetColorU32(color);
        if (fontSize > 0f)
            UiFont.DrawScaled(drawList, position, ink, text, fontSize);
        else
            drawList.AddText(position, ink, text);
    }

    private static void Separator(ImDrawListPtr drawList, float rowHeight, float scale)
    {
        var width = MathF.Max(1f, scale);
        UiLayout.Placeholder(new Vector2(width, rowHeight));
        var min = ImGui.GetItemRectMin();
        var top = MathF.Floor(min.Y + (rowHeight - SeparatorHeight * scale) * 0.5f);
        drawList.AddRectFilled(new Vector2(min.X, top), new Vector2(min.X + width, top + SeparatorHeight * scale), ImGui.GetColorU32(UiColors.IslandBorder));
    }
}
