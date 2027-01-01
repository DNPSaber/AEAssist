using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Mechanics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine.Ui;

// ACR 总览独立浮窗（Popup 3）：左侧导航栏 + 右侧内容区，统一收纳更新日志、循环设置、
// 自定义面板（含热键录制与冲突提示）、自定义样式（含实时迷你预览）、独立面板与自定义页签。
internal sealed class AcrHubWindow
{
    internal const int DefaultNavIndex = 1;
    internal const int PanelsNavIndex = 2;
    private const string HotkeyRecordingBadge = "…";
    private const string PaneItemDragPayloadType = "AE4_HUB_PANE_ITEM";

    private readonly IBindingDispatcher _dispatcher;
    private readonly HotkeyCapture? _hotkeyCapture;
    private readonly HotkeyIconSkin _skin;
    private readonly IClock? _clock;
    private readonly IMemApiData? _data;
    private readonly HostCombatControlsFacade? _hostControls;
    private readonly HostHotkeyBindingsFacade _hotkeyBindings;
    private readonly HostMechanicsControlsFacade _mechanicsControls;
    private readonly CustomUiTabContext _customUiTabContext;
    private readonly AcrPanelContext _inlinePanelContext;
    private bool _customPanelDrawn;
    private string? _customPanelKey;
    private int _selectedNavIndex = DefaultNavIndex;
    private bool _searchInHub;
    private UiDangerButtonState _resetDefaultsState;
    private bool _hotkeyPageSeen;
    private int _lastHotkeyPageFrame = -1;
    private bool _previewPillOn = true;
    private bool _customCatalogLoaded;
    private PackageSessionKey _customCatalogSessionKey;
    private RotationIdentity? _customCatalogRotationIdentity;
    private IReadOnlyList<JobActionInfo> _customJobActions = [];
    private string _customActionSearch = string.Empty;
    private string? _customFilteredQuery;
    private IReadOnlyList<JobActionInfo> _customFilteredActions = [];
    private uint _selectedCustomActionId;
    private CustomHotkeyTargetKind _selectedCustomTargetKind = CustomHotkeyTargetKind.Default;
    private byte _selectedCustomPartySlot = 1;
    private readonly HashSet<string> _coveredHotkeys = new(StringComparer.Ordinal);
    private readonly List<RotationHotkey> _orphanHotkeys = [];
    private PackageSessionKey _conflictCacheSessionKey;
    private long _conflictCacheCustomVersion = -1;
    private RotationUiSnapshot? _conflictCacheSnapshot;
    private int _conflictCacheHotkeyCount = -1;
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _cachedConflictPeers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    public AcrHubWindow(
        IBindingDispatcher dispatcher,
        HotkeyCapture? hotkeyCapture,
        HotkeyIconSkin skin,
        IClock? clock = null,
        IMemApiData? data = null,
        ICombatRoutineService? combatRoutine = null,
        IRotationUiService? ui = null,
        IMechanicsControlService? mechanicsControls = null)
    {
        _dispatcher = dispatcher;
        _hotkeyCapture = hotkeyCapture;
        _skin = skin;
        _clock = clock;
        _data = data;
        _hostControls = combatRoutine is null ? null : new HostCombatControlsFacade(combatRoutine, ui);
        _hotkeyBindings = new HostHotkeyBindingsFacade(ui, hotkeyCapture);
        _mechanicsControls = new HostMechanicsControlsFacade(mechanicsControls, ui);
        _customUiTabContext = new CustomUiTabContext(_hostControls, _hotkeyBindings, _mechanicsControls);
        _inlinePanelContext = new AcrPanelContext(isPoppedOut: false, _hostControls, _hotkeyBindings, _mechanicsControls);
    }

    // 导航条目描述符（纯数据，便于无头测试）。
    internal readonly record struct HubSectionEntry(
        string Key,
        string Label,
        string? Badge,
        int FixedIndex,
        string? PanelKey = null,
        string? CustomTabKey = null);

    internal int SelectedNavIndex => _selectedNavIndex;

    public void SelectPanelsPage() => _selectedNavIndex = PanelsNavIndex;

    // 根据当前 rotation 声明与布局构建左导航列表（纯函数，可在无头测试中断言）。
    internal static IReadOnlyList<HubSectionEntry> BuildNavigationEntries(
        IReadOnlyList<StandalonePanelDescriptor> standalonePanels,
        IReadOnlyList<string> customTabKeys,
        OverlayLayout layout,
        Func<string, string> localize,
        int changelogCount = 0)
    {
        var changelogBadge = changelogCount > 0
            ? string.Create(CultureInfo.InvariantCulture, $"[{changelogCount}]")
            : null;
        var entries = new List<HubSectionEntry>(4 + standalonePanels.Count + customTabKeys.Count)
        {
            new("changelog", localize("combat.hub_nav_changelog"), changelogBadge, 0), // 更新日志
            new("settings", localize("combat.hub_nav_settings"), null, 1),            // 循环设置
            new("panels", localize("combat.hub_nav_panels"), null, 2),                // 自定义面板
            new("style", localize("combat.hub_nav_style"), null, 3),                  // 自定义样式
        };

        for (var i = 0; i < standalonePanels.Count; i++)
        {
            var panel = standalonePanels[i];
            var popped = IsPanelPoppedOut(layout, panel.PanelKey, panel.DefaultPoppedOut);
            var badge = popped ? localize("combat.hub_badge_popped") : null; // 独立
            entries.Add(new($"panel:{panel.PanelKey}", localize(panel.TitleKey), badge, -1, PanelKey: panel.PanelKey));
        }

        for (var i = 0; i < customTabKeys.Count; i++)
        {
            var tabKey = customTabKeys[i];
            entries.Add(new($"tab:{tabKey}", localize(tabKey), null, -1, CustomTabKey: tabKey));
        }

        return entries;
    }

    private static bool IsPanelPoppedOut(OverlayLayout layout, string panelKey, bool defaultPoppedOut)
    {
        for (var i = 0; i < layout.StandalonePanels.Count; i++)
        {
            if (string.Equals(layout.StandalonePanels[i].PanelKey, panelKey, StringComparison.Ordinal))
                return layout.StandalonePanels[i].PoppedOut;
        }
        return defaultPoppedOut;
    }

    // 重置瞬时状态（切换会话 / 卸载 ACR 时调用）。
    public void Reset()
    {
        CancelPanelRecording();
        _selectedNavIndex = DefaultNavIndex;
        _resetDefaultsState.Reset();
        _hotkeyPageSeen = false;
        _lastHotkeyPageFrame = -1;
        _hotkeyCapture?.Cancel();
        _customCatalogLoaded = false;
        _customCatalogSessionKey = default;
        _customCatalogRotationIdentity = null;
        _customJobActions = [];
        _customActionSearch = string.Empty;
        _customFilteredQuery = null;
        _customFilteredActions = [];
        _selectedCustomActionId = 0;
        _selectedCustomTargetKind = CustomHotkeyTargetKind.Default;
        _selectedCustomPartySlot = 1;
    }

    internal void BeginPanelDrawFrame() => _customPanelDrawn = false;

    internal void EndPanelDrawFrame()
    {
        if (!_customPanelDrawn)
            CancelPanelRecording();
    }

    internal void CancelPanelRecording()
    {
        _hotkeyBindings.CancelRecording();
        _customPanelKey = null;
    }

    private void ObserveCustomPanelDraw(string key)
    {
        if (!string.Equals(_customPanelKey, key, StringComparison.Ordinal))
            CancelPanelRecording();
        _customPanelKey = key;
        _customPanelDrawn = true;
    }

    // 在每帧 Update 调用：仅当 ImGui 绘制帧已推进且最新一帧未渲染热键面板（或从未进入热键面板）时作废录制态，
    // 避免失焦限帧等 Update 连续执行多次而尚未经过新一轮 Draw 时误取消录制。
    public void TickHotkeyRecording()
    {
        if (_hotkeyCapture?.IsPanelRecording == true)
            return;

        if (_hotkeyCapture is null || !_hotkeyCapture.IsRecording)
        {
            _hotkeyPageSeen = false;
            return;
        }

        if (!_hotkeyPageSeen)
        {
            _hotkeyCapture.Cancel();
            return;
        }

        var currentFrame = CurrentImGuiFrameOrNegativeOne();
        if (currentFrame < 0 || currentFrame != _lastHotkeyPageFrame)
        {
            _hotkeyPageSeen = false;
            _hotkeyCapture.Cancel();
        }
    }

    private static unsafe int CurrentImGuiFrameOrNegativeOne()
    {
        var context = ImGui.GetCurrentContext();
        return context.IsNull ? -1 : ImGui.GetFrameCount();
    }

    public void Draw(IRotationUiSession session, LoadedRotation? rotation, Func<OverlayLayout, bool> applyLayout)
    {
        var layout = session.OverlayLayout;
        var search = SettingSearch.Target;
        if (SettingSearch.Seeking && search?.StartsWith("hub:", StringComparison.Ordinal) == true)
        {
            if (!layout.HubOpen)
            {
                layout = OverlayLayoutEdit.SetHubOpen(layout, true);
                if (!applyLayout(layout))
                    return;
            }
            _selectedNavIndex = search == CombatSearchItems.HubPresets ? 3 : PanelsNavIndex;
            ImGui.SetNextWindowFocus();
        }
        if (!layout.HubOpen)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowSize(new Vector2(760f * scale, 640f * scale), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(520f * scale, 360f * scale), new Vector2(float.MaxValue, float.MaxValue));

        var rotationTitle = rotation?.DisplayName ?? session.Owner.Rotation.RotationId.Value;
        var hubTitle = App.Loc("combat.hub_window_title", rotationTitle); // ACR 总览 - {0}
        var open = true;
        using var theme = IslandTheme.Push(OverlayItemHelper.ToVector4(layout.AccentColor), fadeId: 0xAE000003u);
        using var window = UiWindow.Begin($"{hubTitle}###acr-hub-{session.Owner.Rotation.RotationId.Value}", ref open, ImGuiWindowFlags.NoCollapse);
        if (!open)
        {
            applyLayout(OverlayLayoutEdit.SetHubOpen(layout, false));
            if (_hotkeyCapture?.IsPanelRecording != true)
                _hotkeyCapture?.Cancel();
            CancelPanelRecording();
            return;
        }

        if (!window.Visible)
            return;

        var standalonePanels = rotation?.Rotation.StandalonePanels ?? [];
        var customTabKeys = rotation?.Rotation.CustomUiTabKeys ?? [];
        var entries = BuildNavigationEntries(standalonePanels, customTabKeys, layout, static key => App.Loc(key), session.Definition.Changelog.Count);

        var navItems = new NavRailItem[entries.Count];
        for (var i = 0; i < entries.Count; i++)
            navItems[i] = new NavRailItem(entries[i].Key, entries[i].Label, entries[i].Badge);

        NavRailLayout.DrawNavigation(
            $"##acr-hub-nav-{session.Owner.Rotation.RotationId.Value}",
            navItems,
            ref _selectedNavIndex,
            165f,
            index =>
            {
                var entry = entries[index];
                switch (entry.FixedIndex)
                {
                    case 0:
                        DrawChangelogPage(session);
                        break;
                    case 1:
                        DrawSettingsPage(session);
                        break;
                    case 2:
                        _searchInHub = search?.StartsWith("hub:", StringComparison.Ordinal) == true;
                        try
                        {
                            DrawCustomPanelsPage(session, rotation, applyLayout);
                        }
                        finally
                        {
                            _searchInHub = false;
                        }
                        break;
                    case 3:
                        DrawStylePage(session, applyLayout, inHub: true);
                        break;
                    default:
                        if (entry.PanelKey is not null && rotation is not null)
                            DrawStandalonePanelInline(session, rotation, standalonePanels, entry.PanelKey, applyLayout);
                        else if (entry.CustomTabKey is not null && rotation is not null)
                            DrawLegacyCustomTab(session, rotation, entry.CustomTabKey);
                        break;
                }
                SettingSearch.FinishContent(hub: true);
            });
    }

    // 以下三个入口把总览窗口里的页直接画进调用方的窗口（不带左侧导航）：状态胶囊展开的设置面板用它们把
    // 热键与面板排版、外观、更新日志收在同一处，不必另开一扇窗口。
    internal void DrawPanelsEmbedded(IRotationUiSession session, LoadedRotation? rotation, Func<OverlayLayout, bool> applyLayout)
        => DrawCustomPanelsPage(session, rotation, applyLayout);

    internal void DrawStyleEmbedded(IRotationUiSession session, Func<OverlayLayout, bool> applyLayout)
        => DrawStylePage(session, applyLayout);

    internal static void DrawChangelogEmbedded(IRotationUiSession session)
        => DrawChangelogPage(session);

    private static void DrawChangelogPage(IRotationUiSession session)
    {
        var entries = session.Definition.Changelog;
        if (entries.Count == 0)
        {
            UiText.Disabled(App.Loc("combat.hub_changelog_empty")); // 当前 ACR 未声明更新日志。
            return;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var item = entries[i];
            var cardTitle = $"{item.Version}  ({item.Date})  {App.Loc(item.TitleKey)}";
            var bullets = item.ItemKeys;
            new Card
            {
                Id = $"hub-changelog-{session.Owner.Rotation.RotationId.Value}-{i}",
                Label = cardTitle,
                ContentsAction = () =>
                {
                    if (bullets.Count == 0)
                    {
                        UiText.Disabled("-");
                        return;
                    }
                    for (var b = 0; b < bullets.Count; b++)
                        UiText.Bullet(App.Loc(bullets[b])); // 更新日志条目（由 ACR 声明）
                },
            }.Draw();
            UiLayout.Spacer();
        }
    }

    private void DrawSettingsPage(IRotationUiSession session)
    {
        if (AcrComponentRenderer.UnsavedSettingsNotice(session) is { } unsaved)
        {
            StatusBadge.Warning(App.Loc("combat.settings_unsaved", unsaved)); // 设置未能保存（{0}），重启后会回退；详见日志
            UiLayout.Spacer();
        }

        var hasControls = session.Definition.Controls.Count > 0;
        var hasSettings = session.Definition.Settings.Count > 0;
        if (!hasControls && !hasSettings)
        {
            UiText.Disabled(App.Loc("combat.hub_settings_empty")); // 当前 ACR 未声明可配置项。
            return;
        }

        if (hasControls)
        {
            AcrComponentRenderer.DrawComponentsInCards(
                session,
                session.Definition.Controls,
                settings: false,
                _dispatcher,
                "hub-controls",
                App.Loc("combat.hub_controls_group"), // 控制开关
                _clock);
        }

        if (hasSettings)
        {
            AcrComponentRenderer.DrawComponentsInCards(
                session,
                session.Definition.Settings,
                settings: true,
                _dispatcher,
                "hub-settings",
                App.Loc("combat.hub_settings_group"), // 高级设置
                _clock);
        }

        UiLayout.Spacer();
        DrawResetDefaults(session);
    }

    private void DrawResetDefaults(IRotationUiSession session)
    {
        var nowMs = _clock?.ElapsedMs ?? (long)(ImGui.GetTime() * 1000.0);
        if (UiDangerButton.Draw(
                App.Loc("combat.reset_defaults"),          // 恢复本页默认值
                App.Loc("combat.reset_defaults_confirm"),  // 再点一次确认恢复默认
                ref _resetDefaultsState,
                nowMs))
        {
            if (DefaultsReset.Apply(session) == 0)
                CoreLogger.Warning("ACR defaults reset wrote nothing.");
            return;
        }

        if (_resetDefaultsState.IsArmed(nowMs) && !ImGui.IsItemHovered() && UiMouse.ClickedAnywhere())
            _resetDefaultsState.Reset();
    }

    private void DrawCustomPanelsPage(IRotationUiSession session, LoadedRotation? rotation, Func<OverlayLayout, bool> applyLayout)
    {
        _hotkeyPageSeen = true;
        _lastHotkeyPageFrame = CurrentImGuiFrameOrNegativeOne();

        var layout = session.OverlayLayout;
        if (ScaledButton.Draw(App.Loc("combat.overlay_show_all"))) // 全部显示
            applyLayout(OverlayLayoutEdit.SetAllVisible(layout, true));
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("combat.overlay_hide_all"))) // 全部隐藏
            applyLayout(OverlayLayoutEdit.SetAllVisible(session.OverlayLayout, false));

        UiLayout.Spacer();

        var conflictPeers = GetCachedConflictPeers(session);
        _coveredHotkeys.Clear();
        var hasHotkeyPane = false;

        for (var i = 0; i < session.OverlayLayout.Panes.Count; i++)
        {
            var pane = session.OverlayLayout.Panes[i];
            var kind = OverlayItemHelper.PaneKind(session, pane.PaneKey);
            if (kind == OverlayPaneKind.Hotkeys)
            {
                hasHotkeyPane = true;
                foreach (var k in pane.Order)
                    _coveredHotkeys.Add(k);
            }
            DrawPaneCard(session, rotation, pane, kind, conflictPeers, applyLayout);
            UiLayout.Spacer();
        }

        // 兜底：若存在未放入任何热键窗格的热键，单独列出一卡以便用户改键。
        _orphanHotkeys.Clear();
        foreach (var hotkey in session.AllHotkeys)
        {
            if (!_coveredHotkeys.Contains(hotkey.Key))
                _orphanHotkeys.Add(hotkey);
        }
        var orphanHotkeys = _orphanHotkeys;

        if (orphanHotkeys.Count > 0)
        {
            new Card
            {
                Id = $"hub-orphan-hotkeys-{session.Owner.Rotation.RotationId.Value}",
                Label = App.Loc("combat.rotation_hotkeys"), // 热键
                ContentsAction = () =>
                {
                    for (var i = 0; i < orphanHotkeys.Count; i++)
                        DrawHotkeyBindingRow(session, orphanHotkeys[i], conflictPeers);
                },
            }.Draw();
            UiLayout.Spacer();
        }

        if (!hasHotkeyPane)
        {
            new Card
            {
                Id = $"hub-custom-hotkeys-{session.Owner.Rotation.RotationId.Value}",
                Label = App.Loc("combat.custom_hotkey_orphan_card"), // 自定义热键
                ContentsAction = () => DrawAddCustomHotkeySection(session, rotation),
            }.Draw();
        }
    }

    private void DrawPaneCard(
        IRotationUiSession session,
        LoadedRotation? rotation,
        OverlayPaneLayout pane,
        OverlayPaneKind? kind,
        IReadOnlyDictionary<string, IReadOnlyList<string>> conflictPeers,
        Func<OverlayLayout, bool> applyLayout)
    {
        var title = OverlayItemHelper.ResolvePaneDisplayTitle(session, pane.PaneKey);
        string PaneLabel(string key)
        {
            if (_searchInHub)
                CombatSearchItems.MarkPane(pane.PaneKey, key);
            return App.Loc(key);
        }

        new Card
        {
            Id = $"hub-pane-{session.Owner.Rotation.RotationId.Value}-{pane.PaneKey}",
            Label = title,
            ContentsAction = () =>
            {
                var visible = pane.Visible;
                if (SettingRow.Toggle($"vis-{pane.PaneKey}", PaneLabel("combat.overlay_visible"), visible, out var nextVis)) // 显示
                    applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { Visible = nextVis }));

                var locked = pane.Locked;
                if (SettingRow.Toggle($"lock-{pane.PaneKey}", PaneLabel("combat.overlay_locked"), locked, out var nextLock)) // 锁定
                    applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { Locked = nextLock }));

                var perRow = pane.PerRow;
                if (SettingRow.SliderInt($"row-{pane.PaneKey}", PaneLabel("combat.overlay_per_row"), ref perRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow)) // 每行个数
                    applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { PerRow = perRow }));

                var paneAlpha = (float)pane.Alpha;
                if (SettingRow.SliderFloat($"alpha-{pane.PaneKey}", PaneLabel("combat.overlay_alpha"), ref paneAlpha, (float)OverlayLayoutLimits.MinAlpha, (float)OverlayLayoutLimits.MaxAlpha, "%.2f")) // 背景不透明度
                    applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { Alpha = paneAlpha }));

                var x = pane.X;
                var y = pane.Y;
                SettingRow.Custom($"pos-{pane.PaneKey}", PaneLabel("combat.overlay_position_label"), 260f, rightWidth => // 浮层坐标
                {
                    var scale = ImGuiHelpers.GlobalScale;
                    var gap = 6f * scale;
                    var recentreText = App.Loc("combat.overlay_recentre"); // 重置位置
                    var buttonW = ImGui.CalcTextSize(recentreText).X + ImGui.GetStyle().FramePadding.X * 2f;
                    var fieldW = ComputeCoordinateFieldWidth(rightWidth, buttonW, gap, scale);
                    ImGui.SetNextItemWidth(fieldW);
                    if (UiInput.DragFloat("##x", ref x, 1f, format: "%.0f"))
                        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { X = x }));
                    ImGui.SameLine(0f, gap);
                    ImGui.SetNextItemWidth(fieldW);
                    if (UiInput.DragFloat("##y", ref y, 1f, format: "%.0f"))
                        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, p => p with { Y = y }));
                    ImGui.SameLine(0f, gap);
                    if (ScaledButton.Small($"{recentreText}##recentre"))
                    {
                        var pos = OverlayGrid.NextPanePosition(OverlayItemHelper.OtherPanes(session.OverlayLayout, pane.PaneKey), ImGui.GetWindowPos(), ImGui.GetWindowSize());
                        applyLayout(OverlayLayoutEdit.Recentre(session.OverlayLayout, pane.PaneKey, pos));
                    }
                });

                UiLayout.Divider();
                UiText.Disabled(App.Loc("combat.overlay_items")); // 项

                // 精简为 4 要素：:: 拖拽手柄 + 显示眼睛开关 + 名称 + 右对齐紧凑热键胶囊（含清除/启停）。
                var scale = ImGuiHelpers.GlobalScale;
                for (var index = 0; index < pane.Order.Count; index++)
                {
                    var key = pane.Order[index];
                    if (_searchInHub && kind == OverlayPaneKind.Hotkeys)
                        CombatSearchItems.MarkDynamic("hub:hotkey:", key);
                    using var itemScope = ImRaii.PushId($"item-{pane.PaneKey}-{key}");
                    var shown = !OverlayItemHelper.ContainsKey(pane.Hidden, key);
                    var label = OverlayItemHelper.OverlayItemLabel(session, key, _data);

                    ImGui.AlignTextToFramePadding();
                    ScaledButton.Small("::##drag");
                    UiTooltip.ForLast(App.Loc("combat.overlay_drag_hint")); // 按住拖动以调整顺序
                    using (var dragSource = ImRaii.DragDropSource())
                    {
                        if (dragSource)
                        {
                            SetPaneItemDragPayload(pane.PaneKey, index);
                            UiText.Label(label);
                        }
                    }
                    using (var dragTarget = ImRaii.DragDropTarget())
                    {
                        if (dragTarget)
                        {
                            if (TryAcceptPaneItemDragPayload(pane.PaneKey, out var fromIndex) && fromIndex != index)
                                RelocatePaneItem(session, pane, fromIndex, index, applyLayout);
                        }
                    }

                    ImGui.SameLine(0f, 4f * scale);
                    var eyeColor = shown ? UiColors.Accent() : UiColors.IslandGrip;
                    if (IslandButton.Icon("##eye", shown ? IslandGlyph.Eye : IslandGlyph.EyeOff, filled: false, label, sideLogical: 24f))
                    {
                        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, target => target with
                        {
                            Hidden = !shown
                                ? OverlayItemHelper.WithoutKey(target.Hidden, key)
                                : OverlayItemHelper.WithKey(target.Hidden, key),
                        }));
                    }
                    UiTooltip.ForLast(shown ? App.Loc("combat.overlay_item_hide_tip") : App.Loc("combat.overlay_item_show_tip")); // 隐藏 / 显示此项

                    ImGui.SameLine(0f, 6f * scale);
                    ImGui.AlignTextToFramePadding();
                    using (UiColors.Push(ImGuiCol.Text, shown ? UiColors.TextPrimary : eyeColor))
                        UiText.Label(label);

                    if (kind == OverlayPaneKind.Hotkeys && FindHotkey(session.AllHotkeys, key) is { } hotkey)
                    {
                        var controlsW = 190f * scale;
                        var targetX = ImGui.GetContentRegionMax().X - controlsW;
                        if (targetX > ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + ImGui.GetScrollX() + 8f * scale)
                            ImGui.SameLine(targetX, 0f);
                        else
                            ImGui.SameLine(0f, 8f * scale);
                        DrawInlineHotkeyControls(session, hotkey, conflictPeers);
                        if (CustomHotkeyDefinition.IsCustomKey(key) && OverlayItemHelper.FindCustomHotkey(session, key) is { } custom)
                            DrawCustomHotkeyEditRow(session, custom);
                    }
                }

                if (kind == OverlayPaneKind.Hotkeys)
                {
                    UiLayout.Divider();
                    DrawAddCustomHotkeySection(session, rotation);
                }
            },
        }.Draw();
    }

    private void DrawCustomHotkeyEditRow(IRotationUiSession session, CustomHotkeyDefinition custom)
    {
        using var indent = UiLayout.Indent();
        DrawTargetCombo(
            $"{App.Loc("combat.custom_hotkey_target")}##custom-target-{custom.Key}", // 释放对象
            custom.TargetKind,
            custom.PartySlot,
            150f,
            (nextKind, nextSlot) => session.UpdateCustomHotkey(
                custom.Key,
                custom.ActionId,
                custom.Label,
                nextKind,
                nextSlot,
                custom.CombatOnly));
        UiLayout.SameLine(() =>
        {
            if (ScaledButton.Small($"{App.Loc("combat.list_remove")}##del-{custom.Key}")) // 移除
            {
                if (_hotkeyCapture is not null && string.Equals(_hotkeyCapture.RecordingFor, custom.Key, StringComparison.Ordinal))
                    _hotkeyCapture.Cancel();
                session.RemoveCustomHotkey(custom.Key);
            }
        });
    }

    private IReadOnlyDictionary<string, IReadOnlyList<string>> GetCachedConflictPeers(IRotationUiSession session)
    {
        var snapshot = session.Snapshot;
        var count = session.AllHotkeys.Count;
        var customVersion = session.CustomHotkeysVersion;
        if (_conflictCacheSessionKey == session.SessionKey
            && _conflictCacheCustomVersion == customVersion
            && ReferenceEquals(_conflictCacheSnapshot, snapshot)
            && _conflictCacheHotkeyCount == count)
        {
            return _cachedConflictPeers;
        }

        _conflictCacheSessionKey = session.SessionKey;
        _conflictCacheCustomVersion = customVersion;
        _conflictCacheSnapshot = snapshot;
        _conflictCacheHotkeyCount = count;
        _cachedConflictPeers = HotkeyConflicts.FindPeers(session.AllHotkeys, session);
        return _cachedConflictPeers;
    }

    private void DrawAddCustomHotkeySection(IRotationUiSession session, LoadedRotation? rotation)
    {
        // 进入「面板」页时按会话/职业懒加载并缓存技能列表，确保默认已预选首项可直接点击添加；
        // 后续帧直接命中缓存，不影响其他页签与默认打开的「设置」页。
        EnsureCustomJobActions(session, rotation);
        var filtered = GetFilteredCustomActions();

        if (_searchInHub)
            SettingSearch.Mark("hub:combat.custom_hotkey_add_section");
        UiText.Label(App.Loc("combat.custom_hotkey_add_section")); // 添加自定义热键
        UiSearchInput.Draw(
            "##custom-hk-search",
            App.Loc("combat.custom_hotkey_search_hint"), // 搜索职业技能名或 ID
            ref _customActionSearch,
            logicalWidth: 240f);

        JobActionInfo? selectedAction = null;
        for (var i = 0; i < filtered.Count; i++)
        {
            if (filtered[i].ActionId == _selectedCustomActionId)
            {
                selectedAction = filtered[i];
                break;
            }
        }
        if (selectedAction is null && filtered.Count > 0)
        {
            selectedAction = filtered[0];
            _selectedCustomActionId = selectedAction.Value.ActionId;
        }

        var actionPreview = selectedAction is { } chosen
            ? FormatActionOptionPreview(chosen)
            : App.Loc("combat.custom_hotkey_empty"); // 当前职业暂无匹配技能

        if (_searchInHub)
            SettingSearch.Mark("hub:combat.custom_hotkey_action");
        var actionComboLabel = $"{App.Loc("combat.custom_hotkey_action")}##custom-hk-action"; // 技能
        using (UiLayout.WithLabeledItemWidth(240f, actionComboLabel))
        {
            UiSelect.Combo(actionComboLabel, actionPreview, () =>
            {
                if (filtered.Count == 0)
                {
                    UiText.Disabled(App.Loc("combat.custom_hotkey_empty")); // 当前职业暂无匹配技能
                    return;
                }

                for (var i = 0; i < filtered.Count; i++)
                {
                    var item = filtered[i];
                    var optionLabel = $"{FormatActionOptionPreview(item)}##act-{item.ActionId}";
                    if (UiSelect.Selectable(optionLabel, item.ActionId == _selectedCustomActionId))
                        _selectedCustomActionId = item.ActionId;
                }
            });
        }

        if (_searchInHub)
            SettingSearch.Mark("hub:combat.custom_hotkey_target");
        var addButtonLabel = App.Loc("combat.list_add"); // + 添加
        var addButtonReserve = ImGui.CalcTextSize(addButtonLabel).X + ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetStyle().ItemSpacing.X;
        DrawTargetCombo(
            $"{App.Loc("combat.custom_hotkey_target")}##custom-hk-target", // 释放对象
            _selectedCustomTargetKind,
            _selectedCustomPartySlot,
            160f,
            (kind, slot) =>
            {
                _selectedCustomTargetKind = kind;
                _selectedCustomPartySlot = slot;
            },
            extraRightScreen: addButtonReserve);

        UiLayout.SameLine();
        using (UiLayout.Disabled(selectedAction is null))
        {
            if (ScaledButton.Draw($"{addButtonLabel}##custom-hk-add") && selectedAction is { } added)
                session.AddCustomHotkey(added.ActionId, added.Name, _selectedCustomTargetKind, _selectedCustomPartySlot);
        }
    }

    private void EnsureCustomJobActions(IRotationUiSession session, LoadedRotation? rotation)
    {
        var rotationIdentity = rotation?.Identity;
        if (_customCatalogLoaded
            && _customCatalogSessionKey == session.SessionKey
            && _customCatalogRotationIdentity == rotationIdentity)
        {
            return;
        }

        _customCatalogLoaded = true;
        _customCatalogSessionKey = session.SessionKey;
        _customCatalogRotationIdentity = rotationIdentity;
        _customJobActions = CustomHotkeyActionCatalog.GetActionsForRotation(
            rotation?.SupportedJobs ?? [],
            session.Catalog,
            _data);
        _customFilteredQuery = null;
        _customFilteredActions = [];
        _selectedCustomActionId = _customJobActions.Count > 0 ? _customJobActions[0].ActionId : 0;
    }

    private IReadOnlyList<JobActionInfo> GetFilteredCustomActions()
    {
        if (string.Equals(_customFilteredQuery, _customActionSearch, StringComparison.Ordinal))
            return _customFilteredActions;

        _customFilteredQuery = _customActionSearch;
        var query = _customActionSearch.Trim();
        if (query.Length == 0)
        {
            _customFilteredActions = _customJobActions;
            return _customFilteredActions;
        }

        var list = new List<JobActionInfo>();
        for (var i = 0; i < _customJobActions.Count; i++)
        {
            var action = _customJobActions[i];
            if (action.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || action.ActionId.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal))
            {
                list.Add(action);
            }
        }

        _customFilteredActions = list;
        return _customFilteredActions;
    }

    private static string FormatActionOptionPreview(in JobActionInfo action)
    {
        var kindTag = action.IsGcd
            ? App.Loc("combat.custom_hotkey_gcd_tag")  // GCD
            : App.Loc("combat.custom_hotkey_ogcd_tag"); // 能力
        var roleTag = action.IsRoleAction
            ? $" · {App.Loc("combat.custom_hotkey_role_tag")}" // 职能
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"Lv.{action.ClassJobLevel} {action.Name} [{kindTag}{roleTag}]");
    }

    internal static float ComputeCoordinateFieldWidth(float rightWidth, float buttonWidth, float gap, float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var maxField = 76f * safeScale;
        if (!float.IsFinite(rightWidth) || rightWidth <= 0f)
            return maxField;

        var remaining = rightWidth - MathF.Max(0f, buttonWidth) - MathF.Max(0f, gap) * 2f;
        if (remaining < 2f)
            return MathF.Min(maxField, MathF.Max(1f, 24f * safeScale));

        return MathF.Min(maxField, MathF.Floor(remaining * 0.5f));
    }

    private static void DrawTargetCombo(
        string comboLabel,
        CustomHotkeyTargetKind selectedKind,
        byte selectedPartySlot,
        float widthLogical,
        Action<CustomHotkeyTargetKind, byte> onSelected,
        float extraRightScreen = 0f)
    {
        var preview = FormatTargetChoice(selectedKind, selectedPartySlot);
        using (UiLayout.WithLabeledItemWidth(widthLogical, comboLabel, extraRightScreen))
        {
            UiSelect.Combo(comboLabel, preview, () =>
            {
                var choices = CustomHotkeyTargets.AllChoices;
                for (var i = 0; i < choices.Length; i++)
                {
                    var choice = choices[i];
                    var isSelected = choice.Kind == selectedKind
                        && (choice.Kind != CustomHotkeyTargetKind.PartySlot || choice.PartySlot == CustomHotkeyDefinition.ClampPartySlot(selectedPartySlot));
                    var optionLabel = $"{FormatTargetChoice(choice.Kind, choice.PartySlot)}##tgt-{(int)choice.Kind}-{choice.PartySlot}";
                    if (UiSelect.Selectable(optionLabel, isSelected) && !isSelected)
                        onSelected(choice.Kind, choice.PartySlot);
                }
            });
        }
    }

    private static string FormatTargetChoice(CustomHotkeyTargetKind kind, byte partySlot) =>
        CustomHotkeyTargets.FormatChoice(kind, partySlot, static (k, args) => args.Length > 0 ? App.Loc(k, args) : App.Loc(k)); // 自定义热键释放对象文案

    private void DrawHotkeyBindingRow(IRotationUiSession session, RotationHotkey hotkey, IReadOnlyDictionary<string, IReadOnlyList<string>> conflictPeers)
    {
        var target = _searchInHub ? CombatSearchItems.MatchDynamic("hub:hotkey:", hotkey.Key) : null;
        var start = target is not null ? ImGui.GetCursorScreenPos() : default;
        using var scope = ImRaii.PushId($"orphan-hk-{hotkey.Key}");
        var label = CustomHotkeyDefinition.IsCustomKey(hotkey.Key)
            ? OverlayItemHelper.OverlayItemLabel(session, hotkey.Key, _data)
            : App.Loc(hotkey.LabelKey); // 热键标签（由 ACR 声明）
        UiText.Label(label);
        UiLayout.SameLine(() => DrawInlineHotkeyControls(session, hotkey, conflictPeers));
        if (target is not null)
            SettingSearch.Mark(target, start, ImGui.GetCursorScreenPos().Y - start.Y - ImGui.GetStyle().ItemSpacing.Y);
        if (CustomHotkeyDefinition.IsCustomKey(hotkey.Key) && OverlayItemHelper.FindCustomHotkey(session, hotkey.Key) is { } custom)
            DrawCustomHotkeyEditRow(session, custom);
    }

    private void DrawInlineHotkeyControls(IRotationUiSession session, RotationHotkey hotkey, IReadOnlyDictionary<string, IReadOnlyList<string>> conflictPeers)
    {
        var recording = _hotkeyCapture is { IsPanelRecording: false, RecordingFor: { } rec }
            && string.Equals(rec, hotkey.Key, StringComparison.Ordinal);
        var (enabled, chord) = session.ReadHotkey(hotkey.Key);
        var badge = recording ? HotkeyRecordingBadge : HotkeyFormatter.Format(chord);

        if (_hotkeyCapture is not null)
        {
            var buttonLabel = recording
                ? $"{HotkeyRecordingBadge}##rec"
                : $"{(chord.KeyCode <= 0 || string.IsNullOrEmpty(badge) ? App.Loc("combat.hub_hotkey_bind") : badge)}##rec"; // 绑定
            var pressed = ScaledButton.Small(buttonLabel);
            var hovered = ImGui.IsItemHovered();
            var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);

            if (recording)
            {
                var wantTextInput = ImGui.GetIO().WantTextInput;
                if (!wantTextInput && ImGui.IsKeyPressed(ImGuiKey.Backspace))
                {
                    // 录制时按退格键：清掉这个热键（和常见的热键录制器一样），不把退格本身绑上去。
                    _hotkeyCapture.Cancel();
                    session.ClearHotkey(hotkey.Key);
                }
                else if (pressed || rightClicked || (!wantTextInput && ImGui.IsKeyPressed(ImGuiKey.Escape)))
                {
                    _hotkeyCapture.Cancel();
                }
                else if (!wantTextInput && _hotkeyCapture.TakeCapturedChord() is { } captured)
                {
                    session.SetHotkey(hotkey.Key, chord.KeyCode <= 0 ? true : enabled, captured);
                    _hotkeyCapture.Cancel();
                }
            }
            else if (rightClicked)
            {
                session.SetHotkey(hotkey.Key, !enabled, chord);
            }
            else if (pressed)
            {
                _hotkeyCapture.Begin(hotkey.Key);
            }

            if (hovered)
            {
                var tip = $"{HotkeyFormatter.Describe(chord)}\n" + (recording
                    ? App.Loc("combat.hotkey_recording")   // 按下要绑定的键…（退格键清除；再点一次、Esc 或右键取消）
                    : App.Loc("combat.hotkey_tile_hint")); // 左键改键，右键启用或禁用
                UiTooltip.ForLast(tip);
            }
        }
        else if (!string.IsNullOrEmpty(badge))
        {
            KeyCap.Draw(badge);
        }

        UiLayout.SameLine(() =>
        {
            using (UiLayout.Disabled(recording || chord.KeyCode <= 0))
            {
                if (IslandButton.Icon("##clr", IslandGlyph.Close, filled: false, App.Loc("combat.hub_hotkey_clear"), sideLogical: 22f)) // 清除
                {
                    if (recording)
                        _hotkeyCapture?.Cancel();
                    session.ClearHotkey(hotkey.Key);
                }
                UiTooltip.ForLast(App.Loc("combat.hub_hotkey_clear")); // 清除
            }
        });

        UiLayout.SameLine(() =>
        {
            if (IslandSwitch.Draw("##en", App.Loc("combat.hub_hotkey_enabled"), enabled, UiColors.Accent())) // 启用
                session.SetHotkey(hotkey.Key, !enabled, chord);
            UiTooltip.ForLast(App.Loc("combat.hub_hotkey_enabled")); // 启用
        });

        if (conflictPeers.TryGetValue(hotkey.Key, out var peers) && peers.Count > 0)
        {
            var conflictLabels = FormatConflictLabels(session.AllHotkeys, peers, k =>
                CustomHotkeyDefinition.IsCustomKey(k)
                    ? OverlayItemHelper.OverlayItemLabel(session, k, _data)
                    : App.Loc(k));
            UiLayout.SameLine(() => StatusBadge.Warning(App.Loc("combat.hotkey_conflict", conflictLabels))); // 与「{0}」同键位
        }
    }

    internal static string FormatConflictLabels(
        IReadOnlyList<RotationHotkey> hotkeys,
        IReadOnlyList<string> peerKeys,
        Func<string, string> localize)
    {
        var labels = new List<string>(peerKeys.Count);
        for (var i = 0; i < peerKeys.Count; i++)
        {
            var peerKey = peerKeys[i];
            var peer = FindHotkey(hotkeys, peerKey);
            labels.Add(peer is not null
                ? (CustomHotkeyDefinition.IsCustomKey(peer.Key) ? localize(peer.Key) : localize(peer.LabelKey))
                : peerKey);
        }
        return string.Join(", ", labels);
    }

    private static void MovePaneItem(IRotationUiSession session, OverlayPaneLayout pane, int from, int to, Func<OverlayLayout, bool> applyLayout)
    {
        if (OrderedListEdit.Move(pane.Order, from, to) is not { } moved)
            return;
        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, target => target with { Order = moved }));
    }

    private static void RelocatePaneItem(IRotationUiSession session, OverlayPaneLayout pane, int from, int to, Func<OverlayLayout, bool> applyLayout)
    {
        if (OrderedListEdit.Relocate(pane.Order, from, to) is not { } relocated)
            return;
        applyLayout(OverlayLayoutEdit.Update(session.OverlayLayout, pane.PaneKey, target => target with { Order = relocated }));
    }

    internal static int EncodePaneItemDragPayload(string paneKey, int index, Span<byte> destination)
    {
        if (string.IsNullOrEmpty(paneKey) || index < 0)
            return 0;

        var keyByteCount = Encoding.UTF8.GetByteCount(paneKey);
        var total = sizeof(int) + keyByteCount;
        if (total > destination.Length)
            return 0;

        BinaryPrimitives.WriteInt32LittleEndian(destination, index);
        Encoding.UTF8.GetBytes(paneKey, destination[sizeof(int)..]);
        return total;
    }

    internal static bool TryDecodePaneItemDragPayload(ReadOnlySpan<byte> payload, string expectedPaneKey, out int fromIndex)
    {
        fromIndex = -1;
        if (string.IsNullOrEmpty(expectedPaneKey) || payload.Length <= sizeof(int))
            return false;

        var expectedBytes = Encoding.UTF8.GetByteCount(expectedPaneKey);
        if (payload.Length != sizeof(int) + expectedBytes)
            return false;

        Span<byte> expectedBuffer = expectedBytes <= 256 ? stackalloc byte[expectedBytes] : new byte[expectedBytes];
        Encoding.UTF8.GetBytes(expectedPaneKey, expectedBuffer);
        if (!payload[sizeof(int)..].SequenceEqual(expectedBuffer))
            return false;

        var candidate = BinaryPrimitives.ReadInt32LittleEndian(payload);
        if (candidate < 0)
            return false;

        fromIndex = candidate;
        return true;
    }

    private static void SetPaneItemDragPayload(string paneKey, int index)
    {
        var needed = sizeof(int) + Encoding.UTF8.GetByteCount(paneKey);
        Span<byte> stackBuffer = stackalloc byte[260];
        var buffer = needed <= stackBuffer.Length ? stackBuffer : new byte[needed];
        var written = EncodePaneItemDragPayload(paneKey, index, buffer);
        if (written > 0)
            ImGui.SetDragDropPayload(PaneItemDragPayloadType, buffer[..written]);
    }

    private static unsafe bool TryAcceptPaneItemDragPayload(string expectedPaneKey, out int fromIndex)
    {
        var payload = ImGui.AcceptDragDropPayload(PaneItemDragPayloadType);
        if (!payload.IsNull && payload.Data is not null && payload.DataSize > sizeof(int))
            return TryDecodePaneItemDragPayload(new ReadOnlySpan<byte>(payload.Data, payload.DataSize), expectedPaneKey, out fromIndex);

        fromIndex = -1;
        return false;
    }

    /// <summary>实时样式预览：按热键窗格的规格画出真实内边距和项间距。</summary>
    /// <param name="session">当前 ACR 的 UI 会话。</param>
    private void DrawStylePreview(IRotationUiSession session)
    {
        var current = session.OverlayLayout;
        var scale = ImGuiHelpers.GlobalScale;
        var accent = OverlayItemHelper.ToVector4(current.AccentColor);
        var metrics = OverlayPaneMetrics.ForPane(OverlayPaneKind.Hotkeys, current.ItemSpacing);

        var pillLabel = App.Loc("combat.hub_preview_pill"); // 爆发
        var pillSize = ChipToggle.MeasureScreen(pillLabel, current.PillHeight);
        var tileSize = HotkeyIconSkin.CellSize(current.IconSize);
        var gapPx = metrics.ItemSpacing * scale;
        var padding = new Vector2(metrics.PaddingX, metrics.PaddingY) * scale;
        var contentSize = new Vector2(pillSize.X + gapPx + tileSize.X, MathF.Max(pillSize.Y, tileSize.Y));
        var totalSize = contentSize + new Vector2(padding.X * 2f, padding.Y * 2f + metrics.ExtraBottom * scale);

        // 先占满整块再在内部画浮层，卡片高度才会跟着内边距一起变化。
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(totalSize);
        ImGui.SetCursorScreenPos(origin + padding);

        var panes = current.Panes;
        var alpha = Math.Clamp(panes.Count > 0 ? (float)panes[0].Alpha : (float)OverlayLayoutLimits.DefaultPaneAlpha, 0f, 1f);
        // 预览位于卡片子窗内：直接按垫底矩形铺圆角底色，随子窗滚动/展开渐隐正常裁剪；
        // 不调用面向顶层无框浮层的 IslandPanel.Begin（它会放开裁剪并叠加毛玻璃与悬停光晕）。
        if (alpha > 0f)
            ImGui.GetWindowDrawList().AddRectFilled(origin, origin + totalSize, ImGui.GetColorU32(UiColors.IslandSurface with { W = alpha }), 14f * scale);

        if (ChipToggle.Draw("##hub-preview-pill", pillLabel, _previewPillOn, accent, pillSize))
            _previewPillOn = !_previewPillOn;

        ImGui.SameLine(0f, gapPx);

        _skin.Draw(
            "hub-preview-tile",
            tileSize,
            null,
            App.Loc("combat.hub_preview_hotkey"), // 热键
            "CB",
            enabled: true,
            active: false,
            troubled: false);

        ImGui.SetCursorScreenPos(origin + new Vector2(0f, totalSize.Y));
    }

    private void DrawStylePage(IRotationUiSession session, Func<OverlayLayout, bool> applyLayout, bool inHub = false)
    {
        // 顶部明确标注浮窗位置与外观为全部 ACR 全局共用，修改后立即生效。
        new Card
        {
            Id = $"hub-style-preview-{session.Owner.Rotation.RotationId.Value}",
            Label = App.Loc("combat.hub_style_preview"), // 实时样式预览
            ContentsAction = () =>
            {
                using (ImRaii.TextWrapPos(0f))
                    UiText.Disabled(App.Loc("combat.style_shared_hint")); // AI 控制、AI 热键浮窗的位置与外观由全部 ACR 共用，修改后立即生效。
                UiLayout.Spacer();
                DrawStylePreview(session);
            },
        }.Draw();

        new Card
        {
            Id = $"hub-style-theme-{session.Owner.Rotation.RotationId.Value}",
            Label = App.Loc("combat.hub_style_theme_section"), // 主题与配色
            ContentsAction = () =>
            {
                if (inHub)
                    SettingSearch.Mark(CombatSearchItems.HubPresets);
                UiText.Disabled(App.Loc("combat.hub_style_presets")); // 主题色预设
                var presets = OverlayItemHelper.AccentPresets;
                for (var i = 0; i < presets.Length; i++)
                {
                    if (i > 0)
                        ImGui.SameLine();
                    var preset = presets[i];
                    var presetLabel = App.Loc(preset.LabelKey); // 预设色名称
                    var swatch = UiColors.ReadableFill(preset.ToVector4(), out var swatchInk);
                    using var colorPush = UiColors.Push(ImGuiCol.Button, swatch);
                    using var hoverPush = UiColors.Push(ImGuiCol.ButtonHovered, UiColors.ScaleRgb(swatch, 1.12f));
                    using var activePush = UiColors.Push(ImGuiCol.ButtonActive, UiColors.ScaleRgb(swatch, 0.88f));
                    using var inkPush = UiColors.Push(ImGuiCol.Text, swatchInk);
                    if (ScaledButton.Draw($"{presetLabel}##preset-{preset.Key}"))
                        applyLayout(OverlayLayoutEdit.SetAccentColor(session.OverlayLayout, preset.R, preset.G, preset.B));
                }

                UiLayout.Spacer();
                var accentVec = OverlayItemHelper.ToVector4(session.OverlayLayout.AccentColor);
                var color = new Vector3(accentVec.X, accentVec.Y, accentVec.Z);
                if (SettingRow.Color("hub-accent", App.Loc("combat.overlay_accent"), ref color)) // 主色
                    applyLayout(OverlayLayoutEdit.SetAccentColor(session.OverlayLayout, color.X, color.Y, color.Z));
            },
        }.Draw();

        new Card
        {
            Id = $"hub-style-dims-{session.Owner.Rotation.RotationId.Value}",
            Label = App.Loc("combat.hub_style_dimensions_section"), // 尺寸与交互
            ContentsAction = () =>
            {
                var current = session.OverlayLayout;
                var iconSize = current.IconSize;
                if (SettingRow.SliderFloat("hub-icon-size", App.Loc("combat.hub_icon_size"), ref iconSize, OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize, "%.0f")) // 热键图标尺寸
                    applyLayout(OverlayLayoutEdit.SetIconSize(session.OverlayLayout, iconSize));

                var pillHeight = current.PillHeight;
                if (SettingRow.SliderFloat("hub-pill-height", App.Loc("combat.hub_pill_height"), ref pillHeight, OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight, "%.0f")) // 开关胶囊高度
                    applyLayout(OverlayLayoutEdit.SetPillHeight(session.OverlayLayout, pillHeight));

                var spacing = current.ItemSpacing;
                if (SettingRow.SliderFloat("hub-item-spacing", App.Loc("combat.hub_item_spacing"), ref spacing, OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing, "%.0f")) // 浮层项间距
                    applyLayout(OverlayLayoutEdit.SetItemSpacing(session.OverlayLayout, spacing));

                var panes = current.Panes;
                var alpha = panes.Count > 0 ? (float)panes[0].Alpha : (float)OverlayLayoutLimits.DefaultPaneAlpha;
                if (SettingRow.SliderFloat("hub-alpha", App.Loc("combat.overlay_alpha"), ref alpha, (float)OverlayLayoutLimits.MinAlpha, (float)OverlayLayoutLimits.MaxAlpha, "%.2f")) // 背景不透明度
                    applyLayout(OverlayLayoutEdit.SetAllAlpha(session.OverlayLayout, alpha));

                if (SettingRow.Toggle("hub-hide-title", App.Loc("combat.hub_hide_title_when_locked"), current.HideTitleWhenLocked, out var nextHide)) // 锁定时隐藏标题栏
                    applyLayout(OverlayLayoutEdit.SetHideTitleWhenLocked(session.OverlayLayout, nextHide));

                if (SettingRow.Toggle("hub-pane-titles", App.Loc("combat.hub_pane_titles"), current.PaneTitles, out var nextShow)) // 显示浮层标题
                    applyLayout(OverlayLayoutEdit.SetPaneTitles(session.OverlayLayout, nextShow));

                if (SettingRow.Toggle("hub-clickthrough", App.Loc("combat.overlay_clickthrough"), current.Clickthrough, out var nextClick,
                        description: App.Loc("combat.overlay_clickthrough_hint"))) // 鼠标穿透
                    applyLayout(session.OverlayLayout with { Clickthrough = nextClick });

                UiLayout.Spacer();
                if (ScaledButton.Draw(App.Loc("combat.hub_reset_style"))) // 恢复默认样式
                    applyLayout(OverlayLayoutEdit.ResetStyle(session.OverlayLayout));

                UiLayout.SameLine(() =>
                {
                    if (ScaledButton.Draw(App.Loc("combat.hub_reset_positions"))) // 重置所有窗格位置
                        ResetAllPanePositions(session, applyLayout);
                });
            },
        }.Draw();

    }

    private static void ResetAllPanePositions(IRotationUiSession session, Func<OverlayLayout, bool> applyLayout)
    {
        var current = session.OverlayLayout;
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var placed = new List<OverlayPaneLayout>(current.Panes.Count);
        for (var i = 0; i < current.Panes.Count; i++)
        {
            var pane = current.Panes[i];
            var pos = OverlayGrid.NextPanePosition(placed, winPos, winSize);
            var updated = pane with { X = pos.X, Y = pos.Y };
            placed.Add(updated);
            current = OverlayLayoutEdit.Recentre(current, pane.PaneKey, pos);
        }
        applyLayout(current);
    }

    private void DrawStandalonePanelInline(
        IRotationUiSession session,
        LoadedRotation rotation,
        IReadOnlyList<StandalonePanelDescriptor> panels,
        string panelKey,
        Func<OverlayLayout, bool> applyLayout)
    {
        StandalonePanelDescriptor? descriptor = null;
        for (var i = 0; i < panels.Count; i++)
        {
            if (string.Equals(panels[i].PanelKey, panelKey, StringComparison.Ordinal))
            {
                descriptor = panels[i];
                break;
            }
        }

        if (descriptor is not { } desc)
            return;

        var poppedOut = IsPanelPoppedOut(session.OverlayLayout, panelKey, desc.DefaultPoppedOut);
        if (ScaledButton.Draw(poppedOut
                ? App.Loc("combat.hub_dock_back")  // 收回总览
                : App.Loc("combat.hub_pop_out")))  // 弹出独立窗口
        {
            applyLayout(OverlayLayoutEdit.ToggleStandalonePanelPopout(
                session.OverlayLayout,
                panelKey,
                desc.DefaultOpen,
                desc.DefaultPoppedOut));
            return;
        }

        UiLayout.Divider();

        if (poppedOut)
        {
            UiText.Disabled(App.Loc("combat.hub_panel_popped_hint")); // 该面板当前已弹出为独立浮动窗口。
            return;
        }

        try
        {
            using var _ = _hostControls?.BeginScope(session.SessionKey, rotation.Key);
            using var hotkeys = _hotkeyBindings.BeginScope(session.SessionKey, rotation.Key);
            using var mechanics = _mechanicsControls.BeginScope(session.SessionKey, rotation.Key);
            ObserveCustomPanelDraw($"panel:{panelKey}");
            rotation.Rotation.DrawStandalonePanel(panelKey, _inlinePanelContext);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"ACR standalone panel '{panelKey}' draw faulted: {ex.Message}");
            CancelPanelRecording();
            StatusBadge.Error(App.Loc("combat.hub_panel_draw_error")); // 面板绘制出错，详见日志
        }
    }

    private void DrawLegacyCustomTab(IRotationUiSession session, LoadedRotation rotation, string tabKey)
    {
        try
        {
            using var _ = _hostControls?.BeginScope(session.SessionKey, rotation.Key);
            using var hotkeys = _hotkeyBindings.BeginScope(session.SessionKey, rotation.Key);
            using var mechanics = _mechanicsControls.BeginScope(session.SessionKey, rotation.Key);
            ObserveCustomPanelDraw($"tab:{tabKey}");
            rotation.Rotation.DrawCustomUiTab(tabKey, _customUiTabContext);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"ACR custom UI tab '{tabKey}' draw faulted: {ex.Message}");
            CancelPanelRecording();
            StatusBadge.Error(App.Loc("combat.hub_panel_draw_error")); // 面板绘制出错，详见日志
        }
    }

    private static RotationHotkey? FindHotkey(IReadOnlyList<RotationHotkey> hotkeys, string key)
    {
        for (var i = 0; i < hotkeys.Count; i++)
            if (string.Equals(hotkeys[i].Key, key, StringComparison.Ordinal))
                return hotkeys[i];
        return null;
    }
}
