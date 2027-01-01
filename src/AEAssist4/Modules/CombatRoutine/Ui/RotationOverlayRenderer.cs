using System.Globalization;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Mechanics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.CombatRoutine;

// 战斗浮层的渲染器：统一绘制三大独立浮窗（Popup 1 热键浮层 / Popup 2 胶囊开关浮层 / Popup 3 ACR 总览窗）
// 与已弹出的 IAcrStandalonePanel 独立工具窗口。
[Service(typeof(IUiOverlayRenderer))]
public sealed class RotationOverlayRenderer : IFrameworkUpdate, IUiOverlayRenderer, IDisposable
{
    public const long LayoutFlushThrottleMs = 500;
    private const long HotkeyActiveMs = 600;
    private const long GateFeedbackDurationMs = 2_000;
    internal const float GcdCooldownToleranceMs = 250f;
    // 冷却剩余不超过该窗口时仍允许点击，让命令能进宿主 3 秒优先请求队列预输入；更长冷却屏蔽点击防止误触。
    internal const float CooldownClickQueueMs = 3_000f;
    private const int MaxCachedCooldownSeconds = 120;
    private static readonly string[] CooldownSecondsText = CreateCooldownSecondsText();

    private readonly IRotationUiService _ui;
    private readonly IBindingDispatcher _dispatcher;
    private readonly ICombatRoutineService _combatRoutine;
    private readonly IClock _clock;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiAction _action;
    private readonly IMemApiData? _data;
    private readonly IMemApiAura? _aura;
    private readonly IMemApiDuty? _duty;
    private readonly IMemApiTargetOutline? _targetOutline;
    private readonly RotationManager? _rotationManager;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly DutyFlowStudioLauncher? _studioLauncher;
    private readonly ILocalization? _localization;
    private bool _recordedCombat;
    private bool _lastFightAvailable;
    private bool _launchReplay;
    private bool _replayLaunchFailed;
    private readonly Configuration? _configuration;
    private readonly IDalamudPluginInterface? _pluginInterface;
    private readonly HostWindowSwitchboard? _hostWindows;
    private readonly HudEditModeService? _hudEditMode;
    private readonly HotkeyIconSkin _skin;
    private readonly AcrHubWindow _hubWindow;
    private readonly StatusCapsule _capsule;
    private readonly SettingsDrawer _drawer;
    private readonly HostCombatControlsFacade _poppedOutHostControls;
    private readonly HotkeyCapture? _hotkeyCapture;
    private readonly HostMechanicsControlsFacade _poppedOutMechanicsControls;
    private readonly Dictionary<string, (HostHotkeyBindingsFacade Bindings, AcrPanelContext Context)> _poppedOutPanelContexts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _drawnPanelKeys = new(StringComparer.Ordinal);
    private readonly Func<OverlayLayout, bool> _applyHubLayout;

    private readonly Dictionary<string, long> _hotkeyActiveUntilMs = new(StringComparer.Ordinal);
    private readonly List<PaneState> _panes = [];
    private readonly Dictionary<string, PanelRuntimeState> _panelStates = new(StringComparer.Ordinal);
    private readonly float[] _columnWidths = new float[OverlayLayoutLimits.MaxPerRow];
    private bool _hasSession;
    private PackageSessionKey _sessionKey;
    private long _customHotkeysVersion = -1;
    private OverlayLayout? _sessionLayout;
    private long? _dirtySinceMs;
    private long _seenGateSequence;
    private long _gateToastExpiresAtMs;
    private HotkeyGateReason _activeGateReason;
    private HotkeyChord _activeGateChord;
    private HotkeyGateReason _cachedGateReason;
    private HotkeyChord _cachedGateChord;
    private string? _cachedGateTemplate;
    private string? _cachedGateText;
    private uint _cachedNoCastingStatusId;
    private string? _cachedNoCastingTemplate;
    private string? _cachedNoCastingText;

    public RotationOverlayRenderer(
        IRotationUiService ui,
        IBindingDispatcher dispatcher,
        IClock clock,
        IMemApiIcon icons,
        IMemApiAction action,
        ICombatRoutineService combatRoutine,
        IMemApiTargetOutline? targetOutline = null,
        RotationManager? rotationManager = null,
        HotkeyCapture? hotkeyCapture = null,
        RuntimePathLayout? pathLayout = null,
        HostWindowSwitchboard? hostWindows = null,
        Configuration? configuration = null,
        IMemApiData? data = null,
        ILocalization? localization = null,
        HudEditModeService? hudEditMode = null,
        IMemApiAura? aura = null,
        IMemApiDuty? duty = null,
        IDalamudPluginInterface? pluginInterface = null,
        CompactCapsuleFrameState? compactState = null,
        DutyFlowStudioLauncher? studioLauncher = null,
        IMechanicsControlService? mechanicsControls = null)
    {
        _ui = ui;
        _dispatcher = dispatcher;
        _combatRoutine = combatRoutine;
        _clock = clock;
        _icons = icons;
        _action = action;
        _data = data;
        _aura = aura;
        _duty = duty;
        _targetOutline = targetOutline;
        _rotationManager = rotationManager;
        _pathLayout = pathLayout;
        _studioLauncher = studioLauncher;
        _localization = localization;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _hostWindows = hostWindows;
        _hudEditMode = hudEditMode;
        _skin = new HotkeyIconSkin(icons);
        _poppedOutHostControls = new HostCombatControlsFacade(combatRoutine, ui);
        _hotkeyCapture = hotkeyCapture;
        _poppedOutMechanicsControls = new HostMechanicsControlsFacade(mechanicsControls, ui);
        _hubWindow = new AcrHubWindow(
            dispatcher,
            hotkeyCapture,
            _skin,
            clock,
            data,
            combatRoutine,
            ui,
            mechanicsControls);
        Func<OverlayLayout, bool> applyLayout = mutated => _ui.Current is { } session && ApplyImmediateLayout(session, mutated);
        _applyHubLayout = mutated => _ui.Current is { } session
            && (ImGui.IsMouseDown(ImGuiMouseButton.Left)
                ? ApplyThrottledLayout(session, mutated)
                : ApplyImmediateLayout(session, mutated));
        _drawer = new SettingsDrawer(dispatcher, clock, BuildLayout, applyLayout, _hubWindow, hostWindows);
        _capsule = new StatusCapsule(combatRoutine, _drawer, BuildLayout, applyLayout, localization, hostWindows, hudEditMode, compactState);
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested += OnHudEditResetAll;
    }

    /// <summary>注销 HUD 布局编辑器的重置事件订阅。</summary>
    public void Dispose()
    {
        ResetPanelContexts();
        _hubWindow.CancelPanelRecording();
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested -= OnHudEditResetAll;
    }

    internal static OverlayLayout BuildResetAllLayout(OverlayLayout layout, Vector2 viewportPos, Vector2 viewportSize)
    {
        var current = OverlayLayoutEdit.SetCapsulePosition(layout, float.NaN, float.NaN);
        var placed = new List<OverlayPaneLayout>(current.Panes.Count);
        for (var i = 0; i < current.Panes.Count; i++)
        {
            var pane = current.Panes[i];
            var pos = OverlayGrid.NextPanePosition(placed, viewportPos, viewportSize);
            placed.Add(pane with { X = pos.X, Y = pos.Y });
            current = OverlayLayoutEdit.Recentre(current, pane.PaneKey, pos);
        }

        for (var i = 0; i < current.StandalonePanels.Count; i++)
        {
            var panel = current.StandalonePanels[i];
            var panelX = viewportPos.X + OverlayLayoutLimits.DefaultOriginX + 360f + i * 24f;
            var panelY = viewportPos.Y + OverlayLayoutLimits.DefaultOriginY + i * 24f;
            current = OverlayLayoutEdit.UpdateStandalonePanel(current, panel.PanelKey, p => p with { X = panelX, Y = panelY });
        }

        return current;
    }

    internal static bool ResetHostOverlayPositions(Configuration configuration)
    {
        var changed = false;
        if (configuration.SharedOverlay is { } shared)
        {
            var resetShared = shared.WithResetPositions();
            if (!ReferenceEquals(resetShared, shared))
            {
                configuration.SharedOverlay = resetShared;
                changed = true;
            }
        }

        if (configuration.StatusCapsule is { } capsule && (capsule.X is not null || capsule.Y is not null))
        {
            configuration.StatusCapsule = capsule with { X = null, Y = null };
            changed = true;
        }

        return changed;
    }

    private void OnHudEditResetAll()
    {
        if (_ui.Current is not { } session)
        {
            if (_configuration is not null && ResetHostOverlayPositions(_configuration) && _pluginInterface is not null)
                _configuration.Save(_pluginInterface);
            return;
        }

        var viewport = ImGui.GetMainViewport();
        var reset = BuildResetAllLayout(session.OverlayLayout, viewport.Pos, viewport.Size);
        for (var i = 0; i < _panes.Count; i++)
            _panes[i].PushGeometry = true;
        foreach (var state in _panelStates.Values)
            state.PushGeometry = true;
        ApplyImmediateLayout(session, reset);
        _ui.FlushHostOverlaySettings();
    }

    public int Priority => UpdatePriorities.OverlayLayoutFlush;

    public void Draw()
    {
        using var panelDrawFrame = BeginPanelDrawFrame();
        // 禁用 PVP：PVP 地图中隐藏所有游戏内浮层，只保留主窗口与恢复图标（默认开启）。
        var hideInPvp = _combatRoutine.IsPvpArea && (_configuration?.DisableInPvp ?? true);

        if (!hideInPvp && _targetOutline?.MarkerPosition is { } position)
            UiWorldMarker.DrawDownTriangle(position);

        if (_ui.Current is not { } session)
        {
            if (_configuration?.OverlayStyle is { } style)
                UiColors.SetAccent(OverlayItemHelper.ToVector4(OverlayStyleDefaults.NormalizeAccent(style.AccentColor)));
            ForgetSession();
            return;
        }

        if (!_hasSession || session.SessionKey != _sessionKey)
            SyncSession(session);
        else
        {
            if (session.CustomHotkeysVersion != _customHotkeysVersion)
                SyncCustomHotkeyItems(session);
            AdoptSessionLayout(session.OverlayLayout);
        }

        var layout = _sessionLayout;
        if (layout is null)
            return;

        SyncGateFeedback();
        if (hideInPvp)
            return;

        var inCombat = _aura?.IsInCombat() == true;
        var visibility = ResolveVisibility(layout, _configuration?.OverlayVisibility,
            inCombat, _duty?.IsInDutyCondition() == true, _hudEditMode?.IsActive == true,
            _configuration?.OverlayVisibility.HideDuringQuestEvent != false
            && _hudEditMode?.IsActive != true
            && _aura?.IsInQuestEventOrCutscene() == true);
        var hasVisibleHotkeysPane = visibility.Hotkeys && HasVisibleHotkeysPane();
        // 全局强调色跟着当前 ACR 布局里选的主色走：主窗口、设置窗口等其余界面读的是同一个。
        UiColors.SetAccent(OverlayItemHelper.ToVector4(layout.AccentColor));

        // Popup 1（热键）与 Popup 2（开关）。显隐匀速淡入淡出：隐藏之后还要再画几帧，把淡出放完。
        for (var index = 0; index < _panes.Count; index++)
        {
            var pane = _panes[index];
            if (pane.Layout is not { } windowLayout)
                continue;
            var paneVisible = windowLayout.Visible && (pane.Kind == OverlayPaneKind.Hotkeys ? visibility.Hotkeys : visibility.Controls);
            var shown = UiAnim.Towards(pane.FadeId, paneVisible ? 1f : 0f, UiAnim.StateSeconds, 0f);
            if (shown <= 0f)
                continue;
            DrawPane(session, layout, pane, windowLayout, hasVisibleHotkeysPane, visibility.Capsule, shown, paneVisible);
        }

        var currentRotation = ResolveLoadedRotation(session);
        _capsule.Draw(session, layout, visibility.Capsule, currentRotation?.DisplayName ?? App.Loc("combat.none")); // 无
        _drawer.Draw(session, layout, visibility.Capsule, currentRotation);

        // Popup 3（ACR 总览）：关闭且无搜索定位时跳过调用，避免每帧分配委托。
        if (layout.HubOpen || SettingSearch.Seeking)
            _hubWindow.Draw(session, currentRotation, _applyHubLayout);

        if (visibility.Controls)
            DrawControlsOnboardingIfNeeded(session, currentRotation, layout, inCombat);

        // 已弹出的 ACR 独立工具面板
        if (currentRotation is not null && visibility.Standalone)
            DrawPoppedOutStandalonePanels(session, currentRotation, session.OverlayLayout);
    }

    public void OnFrameworkUpdate()
    {
        _ui.FlushCapsuleSettings();
        _hubWindow.TickHotkeyRecording();
        UpdateReplayLauncher();

        if (_dirtySinceMs is not { } dirtySince)
            return;
        if (_ui.Current is not { } session || !_hasSession || session.SessionKey != _sessionKey)
        {
            _dirtySinceMs = null;
            return;
        }
        if (_clock.ElapsedMs - dirtySince < LayoutFlushThrottleMs)
            return;

        _dirtySinceMs = null;
        if (BuildLayout() is { } flushLayout)
            session.ApplyOverlayLayout(flushLayout);
    }

    private void UpdateReplayLauncher()
    {
        if (_studioLauncher is null || _pathLayout is null)
            return;

        if (CombatLog.IsActive)
        {
            _recordedCombat |= _aura?.IsInCombat() == true;
            _lastFightAvailable = _replayLaunchFailed = _launchReplay = false;
            return;
        }

        if (_recordedCombat)
        {
            _recordedCombat = false;
            _lastFightAvailable = true;
        }

        if (!_launchReplay)
            return;

        _launchReplay = false;
        var result = _studioLauncher.Launch(
            _pathLayout.PacksDirectory, _pathLayout.BundledPacksDirectory,
            _pathLayout.LogDirectory, _pathLayout.BundledAcrRootDirectory ?? _pathLayout.AcrRootDirectory,
            _localization?.CurrentLanguage ?? _configuration?.UiLanguage, null, _pathLayout.AcrRootDirectory, openLatestReplay: true);
        _replayLaunchFailed = !result.Succeeded;
    }

    private LoadedRotation? ResolveLoadedRotation(IRotationUiSession session)
    {
        var current = _rotationManager?.Snapshot.CurrentRotation;
        if (current is not null && current.SessionKey == session.SessionKey && current.Identity == session.Owner.Rotation)
            return current;
        return null;
    }

    private bool ApplyImmediateLayout(IRotationUiSession session, OverlayLayout mutated)
    {
        if (!session.ApplyOverlayLayout(mutated))
            return false;
        AdoptSessionLayout(session.OverlayLayout);
        _dirtySinceMs = null;
        return true;
    }

    private bool ApplyThrottledLayout(IRotationUiSession session, OverlayLayout mutated)
    {
        var previewApplied = RotationUiService.ApplyOverlayLayoutPreview(session, mutated);
        if (!previewApplied && !session.ApplyOverlayLayout(mutated))
            return false;
        AdoptSessionLayout(session.OverlayLayout);
        _dirtySinceMs ??= _clock.ElapsedMs;
        return true;
    }

    private void SyncSession(IRotationUiSession session)
    {
        ResetPanelContexts();
        _hasSession = true;
        _sessionKey = session.SessionKey;
        _customHotkeysVersion = session.CustomHotkeysVersion;
        _panes.Clear();
        _panelStates.Clear();
        _sessionLayout = null;
        _dirtySinceMs = null;
        _gateToastExpiresAtMs = 0;
        _activeGateReason = HotkeyGateReason.None;
        _capsule.Reset();
        _drawer.Reset();
        _hubWindow.Reset();

        var controls = session.Definition.Controls;
        var hotkeys = session.AllHotkeys;
        var customHotkeys = session.CustomHotkeys;
        var panes = session.Panes;
        var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Controls);
        var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Hotkeys);
        for (var i = 0; i < panes.Count; i++)
        {
            var pane = panes[i];
            var items = BuildItems(pane, controls, hotkeys, customHotkeys, _data);
            if (pane.Kind == OverlayPaneKind.Hotkeys)
                ResolveHotkeyPaneActionIds(session, items);
            var slotKey = ResolveSlotKey(pane.Key, primaryControlsKey, primaryHotkeysKey);
            _panes.Add(new PaneState(pane.Key, slotKey, pane.TitleKey, pane.Kind, items));
        }

        AdoptSessionLayout(session.OverlayLayout);
    }

    private static string ResolveSlotKey(string paneKey, string? primaryControlsKey, string? primaryHotkeysKey)
    {
        if (primaryControlsKey is not null && string.Equals(paneKey, primaryControlsKey, StringComparison.Ordinal))
            return RotationUiService.SynthesizedControlsPaneKey;
        if (primaryHotkeysKey is not null && string.Equals(paneKey, primaryHotkeysKey, StringComparison.Ordinal))
            return RotationUiService.SynthesizedHotkeysPaneKey;
        return paneKey;
    }

    private void SyncCustomHotkeyItems(IRotationUiSession session)
    {
        _customHotkeysVersion = session.CustomHotkeysVersion;
        var controls = session.Definition.Controls;
        var hotkeys = session.AllHotkeys;
        var customHotkeys = session.CustomHotkeys;
        var panes = session.Panes;
        var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Controls);
        var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Hotkeys);

        for (var i = 0; i < panes.Count; i++)
        {
            var pane = panes[i];
            if (pane.Kind != OverlayPaneKind.Hotkeys)
                continue;

            var items = BuildItems(pane, controls, hotkeys, customHotkeys, _data);
            ResolveHotkeyPaneActionIds(session, items);

            var existingIndex = -1;
            for (var p = 0; p < _panes.Count; p++)
            {
                if (string.Equals(_panes[p].Key, pane.Key, StringComparison.Ordinal))
                {
                    existingIndex = p;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                _panes[existingIndex].ReplaceItems(items);
            }
            else
            {
                var slotKey = ResolveSlotKey(pane.Key, primaryControlsKey, primaryHotkeysKey);
                _panes.Add(new PaneState(pane.Key, slotKey, pane.TitleKey, pane.Kind, items));
            }
        }

        AdoptSessionLayout(session.OverlayLayout);
    }

    private void ResolveHotkeyPaneActionIds(IRotationUiSession session, Dictionary<string, OverlayItem> items)
    {
        foreach (var item in items.Values)
        {
            var baseActionId = HotkeyIconResolver.ActionIdFor(session.Definition, session.Catalog, item.IconActionId, item.Binding);
            item.TargetCompatibility = HotkeyIconResolver.TargetCompatibilityFor(session.Catalog, baseActionId);
            if (item.TargetCompatibility is null && baseActionId > 0
                && _data?.GetActionTargetInfo(baseActionId) is { } targetInfo)
                item.TargetCompatibility = HotkeyIconResolver.CompatibilityFromTargetInfo(targetInfo);
            if (item.CustomTargetKind.HasValue && baseActionId > 0)
            {
                var adjusted = _action.CheckActionChange(baseActionId);
                item.ActionId = adjusted > 0 ? adjusted : baseActionId;
            }
            else
            {
                item.ActionId = baseActionId;
            }
        }
    }

    private void ForgetSession()
    {
        ResetPanelContexts();
        if (!_hasSession)
            return;
        _hasSession = false;
        _customHotkeysVersion = -1;
        _panes.Clear();
        _panelStates.Clear();
        _sessionLayout = null;
        _dirtySinceMs = null;
        _gateToastExpiresAtMs = 0;
        _activeGateReason = HotkeyGateReason.None;
        _hotkeyActiveUntilMs.Clear();
        _capsule.Reset();
        _drawer.Reset();
        _hubWindow.Reset();
    }

    private void AdoptSessionLayout(OverlayLayout layout)
    {
        if (ReferenceEquals(layout, _sessionLayout))
            return;
        _sessionLayout = layout;

        for (var i = 0; i < _panes.Count; i++)
        {
            var pane = _panes[i];
            if (FindPane(layout, pane.Key) is not { } row)
            {
                pane.PushGeometry = true;
                continue;
            }

            var changed = pane.Layout is not { } previous
                || row.X != previous.X || row.Y != previous.Y
                || row.Visible != previous.Visible
                || row.PerRow != previous.PerRow
                || !ReferenceEquals(row.Hidden, previous.Hidden);
            pane.Layout = row;
            if (changed)
                pane.PushGeometry = true;
        }

        for (var i = 0; i < layout.StandalonePanels.Count; i++)
        {
            var row = layout.StandalonePanels[i];
            if (!_panelStates.TryGetValue(row.PanelKey, out var state))
            {
                state = new PanelRuntimeState(row.PanelKey);
                _panelStates[row.PanelKey] = state;
            }

            var changed = state.Layout is not { } previous
                || row.X != previous.X || row.Y != previous.Y
                || row.PoppedOut != previous.PoppedOut
                || row.Visible != previous.Visible;
            state.Layout = row;
            if (changed)
                state.PushGeometry = true;
        }
    }

    private const uint PaneFadeIdBase = 0xAE550000u;

    private void DrawPane(IRotationUiSession session, OverlayLayout layout, PaneState pane, OverlayPaneLayout windowLayout,
        bool hasVisibleHotkeysPane, bool capsuleVisible, float shown, bool effectiveVisible)
    {
        // 浮岛面板：窗口本身不画标题、背景和描边，内容后面的半透明垫底由 IslandPanel 画。
        // 浮层出现时不抢焦点：它只是屏幕上的一块显示，不该打断正在操作的窗口。
        var flags = IslandPanel.WindowFlags | ImGuiWindowFlags.NoFocusOnAppearing;
        var hudEditing = _hudEditMode?.IsActive == true;
        var effectivelyLocked = windowLayout.Locked && !hudEditing;
        if (effectivelyLocked)
            flags |= ImGuiWindowFlags.NoMove;
        // 淡出期间（已经隐藏、还在放动画）不再接收点击；HUD 编辑模式下忽略穿透以便拖动。
        if ((layout.Clickthrough && !hudEditing) || !effectiveVisible)
            flags |= ImGuiWindowFlags.NoInputs;

        if (pane.PushGeometry)
        {
            ImGui.SetNextWindowPos(new Vector2(windowLayout.X, windowLayout.Y), ImGuiCond.Always);
            pane.PushGeometry = false;
        }

        // 项间距、内边距与角标留位统一由 metrics 推导。
        var isHotkeys = pane.Kind == OverlayPaneKind.Hotkeys;
        var metrics = OverlayPaneMetrics.ForPane(pane.Kind, layout.ItemSpacing);
        var spacingPx = metrics.ItemSpacing * ImGuiHelpers.GlobalScale;
        var accent = OverlayItemHelper.ToVector4(layout.AccentColor);
        var panel = new IslandPanelStyle(
            (float)windowLayout.Alpha,
            Radius: isHotkeys ? 14f : 16f,
            PaddingX: metrics.PaddingX,
            PaddingY: metrics.PaddingY,
            ExtraBottom: metrics.ExtraBottom);
        using var fade = UiLayout.WithAlpha(shown);
        using var theme = IslandTheme.Push(accent);
        using var spacingStyle = UiLayout.WithItemSpacing(new Vector2(spacingPx, spacingPx));
        using var panelStyle = IslandPanel.PushWindowStyle(panel);

        var title = string.IsNullOrEmpty(pane.TitleKey) ? pane.Key : App.Loc(pane.TitleKey); // 浮层窗格标题（由 ACR 声明）
        using var window = UiWindow.Begin(pane.GetWindowTitle(title), flags);
        if (!window.Visible)
            return;

        ReadBackGeometry(session, pane, windowLayout);
        var currentLayout = pane.Layout ?? windowLayout;

        // 锁定时只有垫底和内容；调整位置时垫底外多一圈缓慢流动的虚线框（淡入淡出）。
        // 调整位置期间里面的开关和热键照常能点：拖动区排在内容之后，只有按住标题、间隙、内边距这些空白处才会拖。
        var editing = (!currentLayout.Locked && !layout.Clickthrough) || hudEditing;
        var outline = UiAnim.Toggle(ImGui.GetID("##pane-outline"), !currentLayout.Locked || hudEditing, UiAnim.StateSeconds);
        using (IslandPanel.Begin(panel with { Outline = outline > 0f ? accent with { W = outline } : null }))
        {
            // 面板左上角的小标题（"AI 热键"、"AI 控制"）：一眼分得清哪块是哪块；可在外观页关掉。
            if (layout.PaneTitles)
            {
                var titleInset = OverlayLayoutLimits.PaneTitleInsetX * ImGuiHelpers.GlobalScale;
                var titleSize = UiFont.Measure(title, UiFont.SmallSize);
                UiLayout.Placeholder(new Vector2(titleSize.X + titleInset, titleSize.Y));
                UiFont.Draw(
                    ImGui.GetWindowDrawList(),
                    UiFont.Snap(ImGui.GetItemRectMin() + new Vector2(titleInset, 0f)),
                    ImGui.GetColorU32(UiColors.IslandGrip),
                    title,
                    UiFont.SmallSize);
            }

            if (pane.Kind == OverlayPaneKind.Controls)
                DrawControlsAlerts(capsuleVisible);

            DrawItems(session, pane, layout, currentLayout);

            if (_lastFightAvailable && effectiveVisible && pane.IsPrimaryControls)
            {
                if (IslandButton.Draw("##last-fight", App.Loc("combat.replay.last_fight"), IslandButtonKind.Bordered, accent))
                    _launchReplay = true;
                if (_replayLaunchFailed)
                    StatusBadge.Error(App.Loc("combat.replay.launch_failed"));
            }

            if (effectiveVisible && (isHotkeys || !hasVisibleHotkeysPane)
                && TryGetActiveGateFeedback(out var gateText))
            {
                StatusBadge.Warning(gateText);
            }
        }

        if (editing && effectiveVisible)
            IslandPanel.DragSurfaceAt("##pane-drag", IslandPanel.LastBackingMin, IslandPanel.LastBackingMax - IslandPanel.LastBackingMin, out _);

        if (!layout.Clickthrough && effectiveVisible)
            DrawPaneContextMenu(session, pane, currentLayout);
    }

    // 精简模式联动：状态胶囊可见、处于精简模式且启用联动时，仅在渲染层暂隐战斗浮层与弹出独立面板，
    // 不改写各窗格自身的 Visible 存档，展开后精确还原原有偏好。
    internal static bool ShouldSuppressOverlays(OverlayLayout layout)
        => layout.CapsuleVisible && layout.CapsuleCompact && layout.CapsuleCompactHidesOverlays;

    internal static (bool Controls, bool Hotkeys, bool Capsule, bool Standalone) ResolveVisibility(
        OverlayLayout layout, OverlayVisibilitySettings? settings, bool inCombat, bool inDuty, bool hudEditing,
        bool inQuestEvent = false)
    {
        // Compact mode applies independently of temporary capsule visibility.
        var hide = !hudEditing && inQuestEvent && settings?.HideDuringQuestEvent != false;
        var expanded = !hide && !ShouldSuppressOverlays(layout);
        return (
            expanded && settings?.Controls.Allows(inCombat, inDuty, hudEditing, hide) != false,
            expanded && settings?.Hotkeys.Allows(inCombat, inDuty, hudEditing, hide) != false,
            !hide && layout.CapsuleVisible && settings?.Capsule.Allows(inCombat, inDuty, hudEditing, hide) != false,
            expanded);
    }

    private bool HasVisibleHotkeysPane()
    {
        for (var i = 0; i < _panes.Count; i++)
        {
            var pane = _panes[i];
            if (pane.Kind == OverlayPaneKind.Hotkeys && pane.Layout is { Visible: true })
                return true;
        }
        return false;
    }

    // 开关面板平时只有开关本身。只有"没在运行"或"临时停手"这类需要用户知道的情况才多出一行提示。
    // 运行状态平时由状态胶囊显示；只有胶囊被藏起来时，暂停/停止才在这里补一行，免得浮层上完全看不出来。
    private void DrawControlsAlerts(bool capsuleVisible)
    {
        var state = capsuleVisible
            ? CombatControlState.Running
            : SegmentedStateBar.MapState(_combatRoutine.IsEnabled, _combatRoutine.IsPaused, _combatRoutine.IsStopped);
        var shown = false;
        if (state == CombatControlState.Paused)
        {
            StatusBadge.Warning(App.Loc("combat.overlay_status_paused")); // 暂停 / PAUSED
            shown = true;
        }
        else if (state != CombatControlState.Running)
        {
            StatusBadge.Error(App.Loc("combat.overlay_status_stopped")); // 停止 / STOPPED
            shown = true;
        }

        if (_combatRoutine.NoCastingStatusId is { } statusId && statusId != 0)
        {
            if (shown)
                ImGui.SameLine();
            StatusBadge.Warning(GetNoCastingStatusLabel(statusId));
        }
    }

    private string GetNoCastingStatusLabel(uint statusId)
    {
        var template = App.Loc("combat.no_casting_status"); // 临时停手（状态 ID {0}）
        if (_cachedNoCastingStatusId == statusId && ReferenceEquals(_cachedNoCastingTemplate, template) && _cachedNoCastingText is not null)
            return _cachedNoCastingText;

        _cachedNoCastingStatusId = statusId;
        _cachedNoCastingTemplate = template;
        _cachedNoCastingText = App.Loc("combat.no_casting_status", statusId); // 临时停手（状态 ID {0}）
        return _cachedNoCastingText;
    }

    private void SyncGateFeedback()
    {
        var diag = _ui.LastGateDiagnosis;
        if (diag.Sequence == _seenGateSequence)
            return;

        _seenGateSequence = diag.Sequence;
        if (diag.Reason == HotkeyGateReason.None)
        {
            _gateToastExpiresAtMs = 0;
            _activeGateReason = HotkeyGateReason.None;
            return;
        }

        _activeGateReason = diag.Reason;
        _activeGateChord = diag.BlockedChord;
        _gateToastExpiresAtMs = _clock.ElapsedMs + GateFeedbackDurationMs;
    }

    private bool TryGetActiveGateFeedback(out string text)
    {
        if (_activeGateReason == HotkeyGateReason.None || _clock.ElapsedMs >= _gateToastExpiresAtMs)
        {
            text = string.Empty;
            return false;
        }

        var key = GateReasonLocKey(_activeGateReason);
        var template = App.Loc(key); // 热键拦截反馈模板
        if (_cachedGateReason != _activeGateReason
            || _cachedGateChord != _activeGateChord
            || !ReferenceEquals(_cachedGateTemplate, template)
            || _cachedGateText is null)
        {
            _cachedGateReason = _activeGateReason;
            _cachedGateChord = _activeGateChord;
            _cachedGateTemplate = template;
            _cachedGateText = App.Loc(key, HotkeyFormatter.Format(_activeGateChord)); // 热键被宿主门拦截原因
        }

        text = _cachedGateText;
        return true;
    }

    private static string GateReasonLocKey(HotkeyGateReason reason) => reason switch
    {
        HotkeyGateReason.Unfocused => "combat.overlay_gate_unfocused",
        HotkeyGateReason.Typing => "combat.overlay_gate_typing",
        HotkeyGateReason.Stopped => "combat.overlay_gate_stopped",
        HotkeyGateReason.Disabled => "combat.overlay_gate_disabled",
        HotkeyGateReason.Paused => "combat.overlay_gate_paused",
        HotkeyGateReason.CombatOnly => "combat.overlay_gate_combat_only",
        _ => "combat.overlay_gate_paused",
    };

    private void DrawPaneContextMenu(IRotationUiSession session, PaneState pane, OverlayPaneLayout current)
    {
        pane.PrepareContextMenu(this, session, current);
        UiPopup.ContextWindow(pane.ContextMenuId, pane.DrawContextMenuAction);
    }

    private void RenderPaneContextMenu(IRotationUiSession session, PaneState pane, OverlayPaneLayout current)
    {
        var lockLabel = current.Locked
            ? App.Loc("combat.overlay_ctx_unlock") // 解锁位置
            : App.Loc("combat.overlay_ctx_lock");  // 锁定位置
        if (UiSelect.Selectable(lockLabel, false))
        {
            ApplyImmediateLayout(session, OverlayLayoutEdit.Update(session.OverlayLayout, pane.Key, p => p with { Locked = !p.Locked }));
        }

        var hiddenCount = CountHiddenRenderableItems(pane, current);
        var customizeLabel = hiddenCount > 0
            ? App.Loc("combat.overlay_ctx_customize_hidden", hiddenCount) // 自定义显示项…（已收起 {0} 项）
            : App.Loc("combat.overlay_ctx_customize");                    // 自定义显示项…
        if (UiSelect.Selectable(customizeLabel, false))
        {
            _hubWindow.SelectPanelsPage();
            ApplyImmediateLayout(session, OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, true));
        }

        var hubOpen = session.OverlayLayout.HubOpen;
        if (UiSelect.Selectable(hubOpen ? App.Loc("home.action_close_hub") : App.Loc("combat.overlay_ctx_open_hub"), false)) // 关闭 / 打开 ACR 总览
        {
            ApplyImmediateLayout(session, OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, !hubOpen));
        }

        if (UiSelect.Selectable(App.Loc("combat.overlay_ctx_hide"), false)) // 隐藏此浮层
        {
            ApplyImmediateLayout(session, OverlayLayoutEdit.Update(session.OverlayLayout, pane.Key, p => p with { Visible = false }));
        }
    }

    private void DrawControlsOnboardingIfNeeded(
        IRotationUiSession session,
        LoadedRotation? currentRotation,
        OverlayLayout layout,
        bool inCombat)
    {
        if (!_ui.IsOverlayControlsOnboardingPending)
            return;

        OverlayPaneLayout? controlsLayout = null;
        for (var i = 0; i < _panes.Count; i++)
        {
            if (_panes[i].Kind == OverlayPaneKind.Controls && _panes[i].Layout is { Visible: true } candidate)
            {
                controlsLayout = candidate;
                break;
            }
        }

        if (!OverlayControlsOnboardingPopup.ShouldShow(
                _ui.IsOverlayControlsOnboardingPending,
                inCombat,
                hideInPvp: false,
                _hudEditMode?.IsActive == true,
                controlsLayout))
        {
            return;
        }

        var rotationName = currentRotation?.DisplayName ?? session.Owner.Rotation.RotationId.Value;
        OverlayControlsOnboardingPopup.Draw(
            session,
            controlsLayout!,
            rotationName,
            OverlayItemHelper.ToVector4(layout.AccentColor),
            _data,
            mutated => ApplyImmediateLayout(session, mutated),
            onComplete: _ui.CompleteOverlayControlsOnboarding,
            onOpenPanels: () =>
            {
                _ui.CompleteOverlayControlsOnboarding();
                _hubWindow.SelectPanelsPage();
                ApplyImmediateLayout(session, OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, true));
            });
    }

    private void ResetPanelContexts()
    {
        foreach (var panel in _poppedOutPanelContexts.Values)
            panel.Bindings.CancelRecording();
        _poppedOutPanelContexts.Clear();
        _drawnPanelKeys.Clear();
    }

    internal PanelDrawFrame BeginPanelDrawFrame()
    {
        _hubWindow.BeginPanelDrawFrame();
        _drawnPanelKeys.Clear();
        return new PanelDrawFrame(this);
    }

    // 每轮绘制结束即释放没有继续绘制的面板录制，避免消费隐藏期间的按键边沿。
    internal readonly struct PanelDrawFrame(RotationOverlayRenderer owner) : IDisposable
    {
        public void Dispose()
        {
            owner._hubWindow.EndPanelDrawFrame();
            foreach (var (key, panel) in owner._poppedOutPanelContexts)
            {
                if (!owner._drawnPanelKeys.Contains(key))
                    panel.Bindings.CancelRecording();
            }
        }
    }

    private static int CountHiddenRenderableItems(PaneState pane, OverlayPaneLayout current)
    {
        if (current.Hidden.Count == 0)
            return 0;
        var hidden = pane.HiddenSetFor(current.Hidden);
        var count = 0;
        for (var i = 0; i < current.Order.Count; i++)
        {
            var key = current.Order[i];
            if (hidden.Contains(key) && pane.Items.TryGetValue(key, out var item) && item.Renderable)
                count++;
        }
        return count;
    }

    private void DrawPoppedOutStandalonePanels(IRotationUiSession session, LoadedRotation rotation, OverlayLayout layout)
    {
        var descriptors = rotation.Rotation.StandalonePanels;
        if (descriptors.Count == 0 || layout.StandalonePanels.Count == 0)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        for (var i = 0; i < layout.StandalonePanels.Count; i++)
        {
            var panelLayout = layout.StandalonePanels[i];
            if (!panelLayout.PoppedOut || !panelLayout.Visible)
                continue;

            if (FindDescriptor(descriptors, panelLayout.PanelKey) is not { } descriptor)
                continue;

            if (!_panelStates.TryGetValue(panelLayout.PanelKey, out var state))
            {
                state = new PanelRuntimeState(panelLayout.PanelKey) { Layout = panelLayout, PushGeometry = true };
                _panelStates[panelLayout.PanelKey] = state;
            }

            var current = state.Layout ?? panelLayout;
            var flags = ImGuiWindowFlags.NoCollapse;
            if (current.Locked)
                flags |= ImGuiWindowFlags.NoMove;
            if (current.Locked && layout.HideTitleWhenLocked)
                flags |= ImGuiWindowFlags.NoTitleBar;
            if (layout.Clickthrough)
                flags |= ImGuiWindowFlags.NoInputs;

            ImGui.SetNextWindowSize(new Vector2(380f * scale, 280f * scale), ImGuiCond.FirstUseEver);
            if (state.PushGeometry)
            {
                ImGui.SetNextWindowPos(new Vector2(current.X, current.Y), ImGuiCond.Always);
                state.PushGeometry = false;
            }

            using var theme = IslandTheme.Push(OverlayItemHelper.ToVector4(layout.AccentColor));
            using var panelColors = PushPanelBackground((float)current.Alpha);
            var title = App.Loc(descriptor.TitleKey); // 独立面板标题（由 ACR 声明）
            var open = true;
            using var window = UiWindow.Begin(state.GetWindowTitle(session.Owner.Rotation.RotationId.Value, descriptor.PanelKey, title), ref open, flags);
            if (!open)
            {
                ApplyImmediateLayout(session, OverlayLayoutEdit.SetStandalonePanelVisible(session.OverlayLayout, descriptor.PanelKey, false));
                continue;
            }

            if (!window.Visible)
                continue;

            ReadBackPanelGeometry(state, current);
            try
            {
                DrawStandalonePanelContent(session, rotation, descriptor.PanelKey);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Popped-out standalone panel '{descriptor.PanelKey}' draw faulted: {ex.Message}");
                StatusBadge.Error(App.Loc("combat.hub_panel_draw_error")); // 面板绘制出错，详见日志
            }

            if (!layout.Clickthrough)
                DrawStandalonePanelContextMenu(session, state, descriptor.PanelKey, state.Layout ?? current);
        }
    }

    internal void DrawStandalonePanelContent(IRotationUiSession session, LoadedRotation rotation, string panelKey)
    {
        if (!_poppedOutPanelContexts.TryGetValue(panelKey, out var panel))
        {
            var bindings = new HostHotkeyBindingsFacade(_ui, _hotkeyCapture);
            panel = (bindings, new AcrPanelContext(isPoppedOut: true, _poppedOutHostControls, bindings, _poppedOutMechanicsControls));
            _poppedOutPanelContexts[panelKey] = panel;
        }

        try
        {
            using var runScope = _poppedOutHostControls.BeginScope(session.SessionKey, rotation.Key);
            using var hotkeyScope = panel.Bindings.BeginScope(session.SessionKey, rotation.Key);
            using var mechanicsScope = _poppedOutMechanicsControls.BeginScope(session.SessionKey, rotation.Key);
            rotation.Rotation.DrawStandalonePanel(panelKey, panel.Context);
            _drawnPanelKeys.Add(panelKey);
        }
        catch
        {
            panel.Bindings.CancelRecording();
            throw;
        }
    }

    private void DrawStandalonePanelContextMenu(IRotationUiSession session, PanelRuntimeState state, string panelKey, StandalonePanelLayout current)
    {
        state.PrepareContextMenu(this, session, panelKey, current);
        UiPopup.ContextWindow(state.ContextMenuId, state.DrawContextMenuAction);
    }

    private void RenderStandalonePanelContextMenu(IRotationUiSession session, string panelKey, StandalonePanelLayout current)
    {
        var lockLabel = current.Locked
            ? App.Loc("combat.overlay_ctx_unlock") // 解锁位置
            : App.Loc("combat.overlay_ctx_lock");  // 锁定位置
        if (UiSelect.Selectable(lockLabel, false))
        {
            ApplyImmediateLayout(session, OverlayLayoutEdit.UpdateStandalonePanel(session.OverlayLayout, panelKey, p => p with { Locked = !p.Locked }));
        }

        if (UiSelect.Selectable(App.Loc("combat.hub_dock_back"), false)) // 收回总览
        {
            var updated = OverlayLayoutEdit.UpdateStandalonePanel(session.OverlayLayout, panelKey, p => p with { PoppedOut = false });
            updated = OverlayLayoutEdit.SetHubOpen(updated, true);
            ApplyImmediateLayout(session, updated);
        }

        if (UiSelect.Selectable(App.Loc("combat.overlay_ctx_hide"), false)) // 隐藏此浮层
        {
            ApplyImmediateLayout(session, OverlayLayoutEdit.SetStandalonePanelVisible(session.OverlayLayout, panelKey, false));
        }
    }

    private void ReadBackGeometry(IRotationUiSession session, PaneState pane, OverlayPaneLayout current)
    {
        if (current.Locked && _hudEditMode?.IsActive != true)
            return;
        var position = ImGui.GetWindowPos();
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            return;
        if (position.X == current.X && position.Y == current.Y)
            return;

        pane.Layout = current with { X = position.X, Y = position.Y };
        var updated = BuildLayout();
        if (RotationUiService.ApplyOverlayLayoutPreview(session, updated))
            AdoptSessionLayout(session.OverlayLayout);
        _dirtySinceMs ??= _clock.ElapsedMs;
    }

    private void ReadBackPanelGeometry(PanelRuntimeState state, StandalonePanelLayout current)
    {
        if (current.Locked)
            return;
        var position = ImGui.GetWindowPos();
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            return;
        if (position.X == current.X && position.Y == current.Y)
            return;

        state.Layout = current with { X = position.X, Y = position.Y };
        _dirtySinceMs ??= _clock.ElapsedMs;
    }

    private void DrawItems(IRotationUiSession session, PaneState pane, OverlayLayout layout, OverlayPaneLayout windowLayout)
    {
        var perRow = Math.Clamp(windowLayout.PerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow);
        var hidden = pane.HiddenSetFor(windowLayout.Hidden);
        var perColumn = pane.Kind == OverlayPaneKind.Controls;
        if (perColumn)
            Array.Clear(_columnWidths, 0, perRow);

        var visibleCount = 0;
        var cell = Vector2.Zero;
        var order = windowLayout.Order;
        for (var index = 0; index < order.Count; index++)
        {
            var key = order[index];
            if (hidden.Contains(key) || !pane.Items.TryGetValue(key, out var counted) || !counted.Renderable)
                continue;
            var measured = MeasureItem(counted, layout);
            if (perColumn)
            {
                // 只按可见项排列。单行未排满时，列号就是该项的可见序号。
                var column = visibleCount % perRow;
                if (measured.X > _columnWidths[column]) _columnWidths[column] = measured.X;
            }
            else if (measured.X > cell.X) cell.X = measured.X;
            if (measured.Y > cell.Y) cell.Y = measured.Y;
            visibleCount++;
        }

        if (visibleCount == 0)
            return;

        var (_, columns) = OverlayGrid.Split(visibleCount, perRow);

        var remainingGcdMs = pane.Kind == OverlayPaneKind.Hotkeys ? _action.GetRemainingGCDMs() : 0f;
        var singleRowHotkeys = pane.Kind == OverlayPaneKind.Hotkeys && visibleCount <= columns;
        var dividerDrawn = false;
        var previousHadIcon = false;
        var slot = 0;
        for (var index = 0; index < order.Count; index++)
        {
            var key = order[index];
            if (hidden.Contains(key) || !pane.Items.TryGetValue(key, out var item) || !item.Renderable)
                continue;

            if (slot % columns != 0)
                ImGui.SameLine();

            var icon = item.IsHotkey ? ResolveIcon(item) : null;
            // 单排热键：图标格和纯文字格之间画一条细分隔线，把技能和宏分成两组。
            if (singleRowHotkeys && slot > 0 && !dividerDrawn && previousHadIcon && icon is null)
            {
                DrawGroupDivider(cell.Y);
                ImGui.SameLine();
                dividerDrawn = true;
            }

            previousHadIcon = icon is not null;
            var size = perColumn ? new Vector2(_columnWidths[slot % columns], cell.Y) : cell;
            using (ImRaii.PushId(item.Key))
                DrawItem(session, item, size, layout, icon, remainingGcdMs);
            slot++;
        }

        var remainder = slot % columns;
        if (remainder != 0)
        {
            for (var index = remainder; index < columns; index++)
            {
                ImGui.SameLine();
                UiLayout.Placeholder(perColumn ? new Vector2(_columnWidths[index], cell.Y) : cell);
            }
        }
    }

    private static void DrawGroupDivider(float height)
    {
        var width = MathF.Max(1f, ImGuiHelpers.GlobalScale);
        UiLayout.Placeholder(new Vector2(width, height));
        ImGui.GetWindowDrawList().AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(UiColors.IslandBorder));
    }

    private static Vector2 MeasureItem(OverlayItem item, OverlayLayout layout)
    {
        if (item.IsHotkey)
        {
            return HotkeyIconSkin.CellSize(layout.IconSize);
        }

        var displayLabel = LocalizeLabel(item.ShortLabelKey ?? item.LabelKey);
        return item.RenderKind switch
        {
            // 胶囊开关：用短标签与 PillHeight 测量，开关两态的尺寸一致，避免切换抖动。
            OverlayItemRenderKind.Toggle => ChipToggle.MeasureScreen(displayLabel, layout.PillHeight),
            _ => MeasureText(displayLabel, layout.PillHeight),
        };
    }

    private static Vector2 MeasureText(string text, float minLogicalHeight)
    {
        var padding = ImGui.GetStyle().FramePadding;
        var size = ImGui.CalcTextSize(text);
        var minH = Math.Clamp(minLogicalHeight, OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight) * ImGuiHelpers.GlobalScale;
        return new Vector2(size.X + padding.X * 2f, MathF.Max(size.Y + padding.Y * 2f, minH));
    }

    private void DrawItem(IRotationUiSession session, OverlayItem item, Vector2 cell, OverlayLayout layout, ImTextureID? icon, float remainingGcdMs)
    {
        switch (item.RenderKind)
        {
            case OverlayItemRenderKind.Toggle:
                DrawToggle(session, item, cell, layout.AccentColor);
                return;
            case OverlayItemRenderKind.Action:
                if (item.IsHotkey)
                    DrawHotkey(session, item, cell, layout.IconSize, icon, remainingGcdMs);
                else
                    DrawAction(session, item, cell);
                return;
            default:
                return;
        }
    }

    private void DrawAction(IRotationUiSession session, OverlayItem item, Vector2 cell)
    {
        var label = LocalizeLabel(item.ShortLabelKey ?? item.LabelKey);
        var clicked = ScaledButton.DrawSized(label, cell);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, label);
        if (clicked && item.Binding is { } binding)
            _dispatcher.Dispatch(binding, session.SessionKey);
        ShowControlTooltip(session, item);
    }

    // Popup 2 开关窗格：渲染浮岛风格胶囊开关 ChipToggle，悬停展示完整标签、说明及关联热键。
    private void DrawToggle(IRotationUiSession session, OverlayItem item, Vector2 cell, double[] accent)
    {
        var on = ReadToggle(session, item);
        var shortLabel = LocalizeLabel(item.ShortLabelKey ?? item.LabelKey);
        var accentColor = OverlayItemHelper.ToVector4(accent);
        if (ChipToggle.Draw("##pill", shortLabel, on, accentColor, cell))
            SetToggle(session, item, !on);
        ShowControlTooltip(session, item);
    }

    internal bool ReadToggle(IRotationUiSession session, OverlayItem item)
    {
        if (item.FrameworkToggle is { } frameworkToggle)
            return frameworkToggle.Read(_combatRoutine);
        var read = session.Snapshot.Controls.Read(item.Key, SettingValueKind.Bool);
        return read.Kind == SettingReadStatus.Found && read.Value.Bool;
    }

    internal void SetToggle(IRotationUiSession session, OverlayItem item, bool enabled)
    {
        if (item.FrameworkToggle is { } frameworkToggle)
            frameworkToggle.Write(_combatRoutine, enabled);
        else
            session.SetControl(item.Key, SettingValue.FromBool(enabled));
    }

    // Popup 1 热键窗格：动态图标尺寸 + CD/充能角标 + 热键角标。
    private void DrawHotkey(IRotationUiSession session, OverlayItem item, Vector2 cell, float iconSize, ImTextureID? icon, float remainingGcdMs)
    {
        var (enabled, chord) = session.ReadHotkey(item.Key);
        var label = icon is null ? (item.CustomDisplayName ?? LocalizeLabel(item.LabelKey)) : null;
        var active = IsHotkeyActive(item.Key);
        // 置灰取"现在能不能按"（多充能还有层时不灰）；CD 数字另取"下一层倒计时"，维持原有显示语义。
        // 两条读数都先扣掉 GCD，避免公共复唱让整排技能在每次 GCD 中误灰。
        // 通过单次批采样复用同一次 ActionManager 指针与调整后 ID。
        float cooldownMs;
        float displayMs;
        bool coolingDown;
        bool actionUnavailable;
        if (item.ActionId == 0)
        {
            cooldownMs = 0f;
            displayMs = 0f;
            coolingDown = false;
            actionUnavailable = false;
        }
        else
        {
            var checkKind = ConditionCheckFor(item.TargetCompatibility, item.CustomTargetKind);
            var sampled = _action.SampleHotkeyUiState(
                item.ActionId,
                checkActionChange: false,
                includeConditionChecks: enabled,
                targetSelfForConditions: checkKind == HotkeyConditionCheck.SelfTarget);
            cooldownMs = NormalizeRemainingCooldownMs(sampled.CooldownMs, remainingGcdMs);
            coolingDown = IsCoolingDown(cooldownMs);
            actionUnavailable = !coolingDown && enabled && (
                !sampled.IsLevelEnough
                || checkKind switch
                {
                    HotkeyConditionCheck.TargetAgnostic => !(sampled.IsUnlocked && sampled.IsResourceSufficient),
                    _ => !sampled.AreConditionsMet,
                });
            displayMs = float.IsFinite(sampled.NextChargeMs) && sampled.NextChargeMs > 0f
                ? NormalizeRemainingCooldownMs(sampled.NextChargeMs, remainingGcdMs)
                : cooldownMs;
        }
        var unavailable = IsHotkeyIconUnavailable(coolingDown, actionUnavailable);
        var result = _skin.Draw(item.ButtonId, cell, icon, label, HotkeyFormatter.FormatCompact(chord), enabled, active,
            troubled: false, unavailable: unavailable, clickBlocked: IsClickBlockedByCooldown(cooldownMs),
            allowFrameOverflow: true);
        if (icon is not null)
            DrawHotkeyStatus(item, result.IconMin, result.IconMax, iconSize, displayMs);

        if (result.Pressed)
            TryInvokeHotkey(session, item);

        ShowHotkeyTooltip(session, item);
    }

    // 点击触发热键：只有真正派发成功才闪高亮框；禁用、门控拒绝或未命中的点击不冒高亮。
    internal bool TryInvokeHotkey(IRotationUiSession session, OverlayItem item)
    {
        if (!session.InvokeHotkey(item.Key, candidate => CombatRoutineHotkeys.Dispatch(_dispatcher, session, candidate)))
            return false;
        _hotkeyActiveUntilMs[item.Key] = _clock.ElapsedMs + HotkeyActiveMs;
        return true;
    }

    // 冷却中点击：短冷却保留预输入（命令可进 3 秒窗口排队），长冷却阻断避免误触；不可读（+∞）与已就绪不阻断。
    internal static bool IsClickBlockedByCooldown(float cooldownMs)
        => float.IsFinite(cooldownMs) && cooldownMs > CooldownClickQueueMs;

    // 与 GCD 剩余重合的读数只是公共复唱，不算技能独立冷却；不可读（+∞）保持原值由 IsCoolingDown 过滤。
    internal static float NormalizeRemainingCooldownMs(float remainingMs, float remainingGcdMs)
        => float.IsFinite(remainingMs) && remainingMs > 0f
           && MathF.Abs(remainingMs - remainingGcdMs) < GcdCooldownToleranceMs
            ? 0f
            : remainingMs;

    // 冷却"正在走"的判据：有限且为正（读不到是 +∞，已就绪是 0，都会被排除）。置灰与 CD 数字共用这一处。
    internal static bool IsCoolingDown(float remainingMs)
        => float.IsFinite(remainingMs) && remainingMs > 0f;

    // 动作级不可用：先查等级（不足时短路），再按释放对象与动作目标类别查使用条件。
    internal static bool IsHotkeyActionUnavailable(IMemApiAction action, uint actionId,
        ActionTargetCompatibility? compatibility, CustomHotkeyTargetKind? customTargetKind)
        => !action.IsLevelEnough(actionId)
            || !AreHotkeyConditionsMet(action, actionId, compatibility, customTargetKind);

    // 图标压暗：独立冷却中，或动作不可用。仅影响样式，不改变派发与点击门。
    internal static bool IsHotkeyIconUnavailable(bool coolingDown, bool actionUnavailable)
        => coolingDown || actionUnavailable;

    // 释放对象决定可用性怎么查：
    // - 自身：按自身目标查原生使用条件（保留状态/资源/召唤物校验，避免敌对目标距离误伤，如战士死斗）；
    // - 友方/倒地队友/地面或自定义的非当前目标释放对象：只查解锁与资源（命令自行选人或落点）；
    // - 其余沿用按当前目标判定的原生使用条件（忽略复唱与读条/动画锁）。
    internal static bool AreHotkeyConditionsMet(IMemApiAction action, uint actionId,
        ActionTargetCompatibility? compatibility, CustomHotkeyTargetKind? customTargetKind)
        => ConditionCheckFor(compatibility, customTargetKind) switch
        {
            HotkeyConditionCheck.SelfTarget => action.AreUseConditionsMet(actionId, targetSelf: true),
            HotkeyConditionCheck.TargetAgnostic => action.IsUnlocked(actionId) && action.IsResourceSufficient(actionId),
            _ => action.AreUseConditionsMet(actionId),
        };

    // 可用性判定方式：自身目标 / 不依赖当前目标 / 按当前目标的原生条件。
    public enum HotkeyConditionCheck : byte
    {
        Native,
        SelfTarget,
        TargetAgnostic,
    }

    // 自定义热键的释放对象优先于动作目录的目标兼容类别：
    // 选自己走自身目标检查；选目标的目标/焦点/鼠标悬停/上次敌对或队友/最低血量队友/指定小队槽位时走不依赖当前目标的检查；
    // 默认与当前目标（以及 ACR 声明热键）沿用动作目标兼容类别。
    internal static HotkeyConditionCheck ConditionCheckFor(
        ActionTargetCompatibility? compatibility, CustomHotkeyTargetKind? customTargetKind)
    {
        if (customTargetKind is { } custom)
        {
            if (custom == CustomHotkeyTargetKind.Self)
                return HotkeyConditionCheck.SelfTarget;
            if (custom is CustomHotkeyTargetKind.TargetOfTarget
                or CustomHotkeyTargetKind.FocusTarget
                or CustomHotkeyTargetKind.MouseOver
                or CustomHotkeyTargetKind.LastSelectedHostile
                or CustomHotkeyTargetKind.LowestHpPartyMember
                or CustomHotkeyTargetKind.LastSelectedPartyMember
                or CustomHotkeyTargetKind.PartySlot)
                return HotkeyConditionCheck.TargetAgnostic;
        }

        return compatibility switch
        {
            ActionTargetCompatibility.Self => HotkeyConditionCheck.SelfTarget,
            ActionTargetCompatibility.Friendly
                or ActionTargetCompatibility.DeadPartyMember
                or ActionTargetCompatibility.Ground => HotkeyConditionCheck.TargetAgnostic,
            _ => HotkeyConditionCheck.Native,
        };
    }

    private void DrawHotkeyStatus(OverlayItem item, Vector2 iconMin, Vector2 iconMax, float iconSize, float remainingMs)
    {
        if (item.ActionId == 0)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var drawList = ImGui.GetWindowDrawList();
        if (IsCoolingDown(remainingMs) && remainingMs < 3_600_000f)
        {
            var wholeSeconds = (int)MathF.Ceiling(remainingMs / 1000f);
            var seconds = (uint)wholeSeconds < (uint)CooldownSecondsText.Length
                ? CooldownSecondsText[wholeSeconds]
                : wholeSeconds.ToString(CultureInfo.InvariantCulture);
            // 冷却秒数画在格子正中间，字号取格子边长的一半（随图标尺寸缩放），外加一圈黑色描边保证在亮色图标上也看得清。
            var side = MathF.Min(iconMax.X - iconMin.X, iconMax.Y - iconMin.Y);
            var fontSize = MathF.Max(14f * scale, MathF.Round(side * 0.5f));
            var font = ImGui.GetFont();
            var textSize = ImGui.CalcTextSize(seconds) * (fontSize / MathF.Max(1f, ImGui.GetFontSize()));
            var center = (iconMin + iconMax) * 0.5f;
            var position = UiFont.Snap(center - textSize * 0.5f);
            // 描边宽度随 DPI 缩放、至少 1px，只勾出字形轮廓不显成厚重阴影。
            var outline = MathF.Max(1f, MathF.Round(scale));
            // 颜色经 GetColorU32 才跟随样式透明度，浮层淡入/淡出时文字与面板一起渐隐。
            var outlineColor = ImGui.GetColorU32(0xFF000000u);
            var fillColor = ImGui.GetColorU32(0xFFFFFFFFu);
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    drawList.AddText(font, fontSize, position + new Vector2(dx * outline, dy * outline), outlineColor, seconds);
                }
            }
            // 正文字体放大绘制时字形边缘带半透明抗锯齿，垫着黑描边会发灰；完全不透明时白色填充叠三层补满，
            // 淡入/淡出阶段只画一遍，避免半透明叠画把不透明度抬得比面板高。
            var fillPasses = ImGui.GetStyle().Alpha >= 0.99f ? 3 : 1;
            for (var pass = 0; pass < fillPasses; pass++)
                drawList.AddText(font, fontSize, position, fillColor, seconds);
        }

        if (_action.MaxCharges(item.ActionId) <= 1)
            return;
        var charges = (int)_action.CurrentCharges(item.ActionId);
        var pip = HotkeyIconSkin.TileSideFor(iconSize) * 0.3f;
        // 右下角现在是键位角标，充能层数挪到右上角。
        _skin.DrawCharge(drawList, charges, new Vector2(iconMax.X - pip - 2f * scale, iconMin.Y + 2f * scale), pip);
    }

    internal bool IsHotkeyActive(string key)
        => _hotkeyActiveUntilMs.TryGetValue(key, out var until) && _clock.ElapsedMs < until;

    private static void ShowControlTooltip(IRotationUiSession session, OverlayItem item)
    {
        if (!ImGui.IsItemHovered())
            return;

        var label = LocalizeLabel(item.LabelKey);
        var description = LocalizeLabel(item.DescriptionKey ?? string.Empty);
        var boundHotkeys = OverlayItemHelper.FormatBoundHotkeys(session, item.Key);
        if (label.Length == 0 && description.Length == 0 && boundHotkeys is null)
            return;

        var text = label;
        if (description.Length > 0)
            text = text.Length > 0 ? $"{text}\n{description}" : description;
        if (!string.IsNullOrEmpty(boundHotkeys))
            text = $"{text}\n{App.Loc("combat.overlay_bound_hotkey", boundHotkeys)}"; // 热键：{0}
        UiTooltip.ForLast(text);
    }

    private static void ShowHotkeyTooltip(IRotationUiSession session, OverlayItem item)
    {
        if (!ImGui.IsItemHovered())
            return;
        var (enabled, chord) = session.ReadHotkey(item.Key);
        var title = item.CustomDisplayName ?? LocalizeLabel(item.LabelKey);
        var text = $"{title}\n{HotkeyFormatter.Describe(chord)}";
        if (item.CustomTargetKind is { } targetKind)
        {
            var targetLabel = CustomHotkeyTargets.FormatChoice(targetKind, item.CustomPartySlot,
                static (k, args) => args.Length > 0 ? App.Loc(k, args) : App.Loc(k)); // 自定义热键释放对象
            text += "\n" + App.Loc("combat.custom_hotkey_tooltip_target", targetLabel); // 释放对象：{0}
        }
        if (!enabled)
            text += "\n" + App.Loc("combat.overlay_hotkey_disabled"); // 已禁用：按下去不会派发
        if (item.RepeatIntervalMs > 0)
            text += "\n" + App.Loc("combat.overlay_hotkey_repeat", item.RepeatDelayMs, item.RepeatIntervalMs); // 长按重复：{0}ms 后开始，此后每 {1}ms
        UiTooltip.ForLast(text);
    }

    private static string LocalizeLabel(string labelKey) => string.IsNullOrEmpty(labelKey) ? string.Empty : App.Loc(labelKey); // 控件/项标签（由 ACR 声明）

    // 独立面板的窗口底按存档里的透明度画；其余配色来自浮岛主题。
    private static ImRaii.ColorDisposable PushPanelBackground(float alpha)
    {
        var backgroundAlpha = Math.Clamp(alpha, (float)OverlayLayoutLimits.MinAlpha, (float)OverlayLayoutLimits.MaxAlpha);
        var surface = UiColors.IslandSurface with { W = backgroundAlpha };
        return UiColors
            .Push(ImGuiCol.WindowBg, surface)
            // 标题栏与窗口背景同透明度：否则透明背景上会留下一条深色标题条。
            .Push(ImGuiCol.TitleBg, surface)
            .Push(ImGuiCol.TitleBgActive, surface)
            .Push(ImGuiCol.TitleBgCollapsed, surface);
    }

    private OverlayLayout BuildLayout()
    {
        var current = _sessionLayout ?? _ui.Current?.OverlayLayout;
        if (current is null)
            throw new InvalidOperationException("Overlay layout is not initialized.");

        var rows = new List<OverlayPaneLayout>(_panes.Count + current.Panes.Count);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < _panes.Count; index++)
        {
            if (_panes[index].Layout is { } row)
            {
                rows.Add(row);
                seenKeys.Add(row.PaneKey);
            }
        }
        // 保留尚未绑定到 _panes 或缺少运行期布局的既有窗格记录，避免写出 null 或丢失存档项。
        for (var index = 0; index < current.Panes.Count; index++)
        {
            var existing = current.Panes[index];
            if (existing is not null && seenKeys.Add(existing.PaneKey))
                rows.Add(existing);
        }

        if (_panelStates.Count == 0 || current.StandalonePanels.Count == 0)
            return current with { Panes = rows.ToArray() };

        var panelRows = new StandalonePanelLayout[current.StandalonePanels.Count];
        for (var i = 0; i < panelRows.Length; i++)
        {
            var existing = current.StandalonePanels[i];
            panelRows[i] = _panelStates.TryGetValue(existing.PanelKey, out var state) && state.Layout is { } updated
                ? updated
                : existing;
        }
        return current with { Panes = rows.ToArray(), StandalonePanels = panelRows };
    }

    private static OverlayPaneLayout? FindPane(OverlayLayout layout, string key)
    {
        for (var index = 0; index < layout.Panes.Count; index++)
            if (string.Equals(layout.Panes[index].PaneKey, key, StringComparison.Ordinal))
                return layout.Panes[index];
        return null;
    }

    private static StandalonePanelDescriptor? FindDescriptor(IReadOnlyList<StandalonePanelDescriptor> descriptors, string panelKey)
    {
        for (var i = 0; i < descriptors.Count; i++)
            if (string.Equals(descriptors[i].PanelKey, panelKey, StringComparison.Ordinal))
                return descriptors[i];
        return null;
    }

    public static Dictionary<string, OverlayItem> BuildItems(
        OverlayPane pane,
        IReadOnlyList<UiControl> controls,
        IReadOnlyList<RotationHotkey> hotkeys)
        => BuildItems(pane, controls, hotkeys, customHotkeys: null, data: null);

    public static Dictionary<string, OverlayItem> BuildItems(
        OverlayPane pane,
        IReadOnlyList<UiControl> controls,
        IReadOnlyList<RotationHotkey> hotkeys,
        IReadOnlyList<CustomHotkeyDefinition>? customHotkeys,
        IMemApiData? data)
    {
        var items = new Dictionary<string, OverlayItem>(pane.ItemKeys.Count, StringComparer.Ordinal);
        var itemKeys = pane.ItemKeys;
        for (var i = 0; i < itemKeys.Count; i++)
        {
            var key = itemKeys[i];
            if (pane.Kind == OverlayPaneKind.Hotkeys)
            {
                var custom = FindCustomHotkey(customHotkeys, key);
                var hotkey = FindHotkey(hotkeys, key);
                items[key] = hotkey is null
                    ? OverlayItem.Unrenderable(key)
                    : new OverlayItem(key, OverlayItemRenderKind.Action, hotkey.LabelKey, hotkey.Binding, isHotkey: true)
                    {
                        RepeatDelayMs = hotkey.RepeatDelayMs,
                        RepeatIntervalMs = hotkey.RepeatIntervalMs,
                        IconFile = hotkey.IconFile,
                        IconId = hotkey.IconId,
                        IconActionId = hotkey.IconActionId,
                        CustomDisplayName = custom is null ? null : CustomHotkeyActionCatalog.ResolveDisplayName(custom, data),
                        CustomTargetKind = custom?.TargetKind,
                        CustomPartySlot = custom?.PartySlot ?? 1,
                    };
                continue;
            }

            if (FrameworkCombatToggle.FindOverlayToggle(key, controls, hotkeys) is { } toggle)
            {
                items[key] = new OverlayItem(key, OverlayItemRenderKind.Toggle, toggle.LabelKey, binding: null, isHotkey: false)
                {
                    ShortLabelKey = toggle.ShortLabelKey,
                    DescriptionKey = toggle.DescriptionKey,
                    FrameworkToggle = toggle,
                };
                continue;
            }

            if (FindControl(controls, key) is not { } control)
            {
                items[key] = OverlayItem.Unrenderable(key);
                continue;
            }

            var kind = OverlayItemKind.Classify(control.Kind);
            if (kind == OverlayItemRenderKind.Omitted)
                CoreLogger.Debug($"Overlay pane '{pane.Key}' lists a value control '{key}' ({control.Kind}); value controls are not drawn on the overlay.");
            items[key] = new OverlayItem(key, kind, control.LabelKey, control.Binding, isHotkey: false)
            {
                ShortLabelKey = control.ShortLabelKey,
                DescriptionKey = control.DescriptionKey,
            };
        }
        return items;
    }

    public ImTextureID? ResolveIcon(OverlayItem item)
    {
        if (!item.IsHotkey || !item.Renderable)
            return null;

        return HotkeyIconResolver.Resolve(_icons, item.IconFile, item.IconId, item.ActionId, _pathLayout?.ResourcesDirectory);
    }

    private static UiControl? FindControl(IReadOnlyList<UiControl> controls, string key)
    {
        for (var index = 0; index < controls.Count; index++)
            if (string.Equals(controls[index].Key, key, StringComparison.Ordinal))
                return controls[index];
        return null;
    }

    private static CustomHotkeyDefinition? FindCustomHotkey(IReadOnlyList<CustomHotkeyDefinition>? customHotkeys, string key)
    {
        if (customHotkeys is null)
            return null;
        for (var index = 0; index < customHotkeys.Count; index++)
            if (string.Equals(customHotkeys[index].Key, key, StringComparison.Ordinal))
                return customHotkeys[index];
        return null;
    }

    private static RotationHotkey? FindHotkey(IReadOnlyList<RotationHotkey> hotkeys, string key)
    {
        for (var index = 0; index < hotkeys.Count; index++)
            if (string.Equals(hotkeys[index].Key, key, StringComparison.Ordinal))
                return hotkeys[index];
        return null;
    }

    private static string[] CreateCooldownSecondsText()
    {
        var values = new string[MaxCachedCooldownSeconds + 1];
        for (var i = 0; i < values.Length; i++)
            values[i] = i.ToString(CultureInfo.InvariantCulture);
        return values;
    }

    private sealed class PaneState
    {
        public string Key { get; }
        public string TitleKey { get; }
        public OverlayPaneKind Kind { get; }
        public bool IsPrimaryControls { get; }
        public Dictionary<string, OverlayItem> Items { get; private set; }
        public void ReplaceItems(Dictionary<string, OverlayItem> items) => Items = items;
        public string WindowIdSuffix { get; }
        public string ContextMenuId { get; }
        public Action DrawContextMenuAction { get; }
        public uint FadeId { get; }
        public OverlayPaneLayout? Layout { get; set; }
        public bool PushGeometry { get; set; }
        private IReadOnlyList<string>? _hiddenSource;
        private HashSet<string> _hidden = new(StringComparer.Ordinal);
        private string? _cachedTitleSource;
        private string? _cachedWindowTitle;
        private RotationOverlayRenderer? _menuRenderer;
        private IRotationUiSession? _menuSession;
        private OverlayPaneLayout? _menuCurrent;

        public PaneState(string key, string slotKey, string titleKey, OverlayPaneKind kind, Dictionary<string, OverlayItem> items)
        {
            Key = key;
            TitleKey = titleKey;
            Kind = kind;
            Items = items;
            IsPrimaryControls = kind == OverlayPaneKind.Controls && slotKey == RotationUiService.SynthesizedControlsPaneKey;
            FadeId = PaneFadeIdBase ^ ComputeStableHash(slotKey);
            WindowIdSuffix = "###acr-overlay-" + slotKey;
            ContextMenuId = "##overlay-ctx-" + key;
            DrawContextMenuAction = DrawContextMenu;
        }

        private static uint ComputeStableHash(string text)
        {
            var hash = 2166136261u;
            for (var i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }
            return hash;
        }

        public string GetWindowTitle(string title)
        {
            if (ReferenceEquals(title, _cachedTitleSource) && _cachedWindowTitle is not null)
                return _cachedWindowTitle;
            _cachedTitleSource = title;
            _cachedWindowTitle = title + WindowIdSuffix;
            return _cachedWindowTitle;
        }

        public void PrepareContextMenu(RotationOverlayRenderer renderer, IRotationUiSession session, OverlayPaneLayout current)
        {
            _menuRenderer = renderer;
            _menuSession = session;
            _menuCurrent = current;
        }

        private void DrawContextMenu()
        {
            if (_menuRenderer is not null && _menuSession is not null && _menuCurrent is not null)
                _menuRenderer.RenderPaneContextMenu(_menuSession, this, _menuCurrent);
        }

        public HashSet<string> HiddenSetFor(IReadOnlyList<string> hidden)
        {
            if (ReferenceEquals(hidden, _hiddenSource))
                return _hidden;
            _hiddenSource = hidden;
            _hidden = new HashSet<string>(hidden, StringComparer.Ordinal);
            return _hidden;
        }
    }

    private sealed class PanelRuntimeState
    {
        public string ContextMenuId { get; }
        public Action DrawContextMenuAction { get; }
        public StandalonePanelLayout? Layout { get; set; }
        public bool PushGeometry { get; set; }
        private string? _cachedRotationId;
        private string? _cachedWindowIdSuffix;
        private string? _cachedTitleSource;
        private string? _cachedWindowTitle;
        private RotationOverlayRenderer? _menuRenderer;
        private IRotationUiSession? _menuSession;
        private string? _menuPanelKey;
        private StandalonePanelLayout? _menuCurrent;

        public PanelRuntimeState(string panelKey)
        {
            ContextMenuId = "##panel-ctx-" + panelKey;
            DrawContextMenuAction = DrawContextMenu;
        }

        public string GetWindowTitle(string rotationId, string panelKey, string title)
        {
            if (!string.Equals(_cachedRotationId, rotationId, StringComparison.Ordinal) || _cachedWindowIdSuffix is null)
            {
                _cachedRotationId = rotationId;
                _cachedWindowIdSuffix = $"###acr-panel-{rotationId}-{panelKey}";
                _cachedWindowTitle = null;
            }
            if (ReferenceEquals(title, _cachedTitleSource) && _cachedWindowTitle is not null)
                return _cachedWindowTitle;
            _cachedTitleSource = title;
            _cachedWindowTitle = title + _cachedWindowIdSuffix;
            return _cachedWindowTitle;
        }

        public void PrepareContextMenu(RotationOverlayRenderer renderer, IRotationUiSession session, string panelKey, StandalonePanelLayout current)
        {
            _menuRenderer = renderer;
            _menuSession = session;
            _menuPanelKey = panelKey;
            _menuCurrent = current;
        }

        private void DrawContextMenu()
        {
            if (_menuRenderer is not null && _menuSession is not null && _menuPanelKey is not null && _menuCurrent is not null)
                _menuRenderer.RenderStandalonePanelContextMenu(_menuSession, _menuPanelKey, _menuCurrent);
        }
    }

    /// <summary>浮层窗格中的单个可绘制项投影。</summary>
    public sealed class OverlayItem(string key, OverlayItemRenderKind renderKind, string labelKey, Binding? binding, bool isHotkey)
    {
        public string Key { get; } = key;
        public string ButtonId { get; } = "##" + key;
        public OverlayItemRenderKind RenderKind { get; } = renderKind;
        public bool Renderable => RenderKind != OverlayItemRenderKind.Omitted;
        public string LabelKey { get; } = labelKey;
        public string? ShortLabelKey { get; init; }
        public Binding? Binding { get; } = binding;
        public bool IsHotkey { get; } = isHotkey;
        internal FrameworkCombatToggle? FrameworkToggle { get; init; }
        public string? DescriptionKey { get; init; }
        public int RepeatDelayMs { get; init; }
        public int RepeatIntervalMs { get; init; }
        public string? IconFile { get; init; }
        public uint IconId { get; init; }
        public uint IconActionId { get; init; }
        public string? CustomDisplayName { get; init; }
        public CustomHotkeyTargetKind? CustomTargetKind { get; init; }
        public byte CustomPartySlot { get; init; } = 1;
        public uint ActionId { get; set; }
        public ActionTargetCompatibility? TargetCompatibility { get; set; }

        public static OverlayItem Unrenderable(string key)
            => new(key, OverlayItemRenderKind.Omitted, string.Empty, binding: null, isHotkey: false);
    }
}
