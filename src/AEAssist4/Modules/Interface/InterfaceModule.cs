using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.TankSupportBar;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.Interface;

// 主窗口「界面」模块：集中管理语言、毛玻璃与热键栏模拟、悬浮图标、状态胶囊、全局浮层样式与近战身位提示设置。
[Module]
internal sealed partial class InterfaceModule : IModule
{
    private const float ComboWidth = 320f;
    private const float PositionalItemWidth = 184f;
    internal const string PositionalKey = "combat.melee_positional_";

    private static readonly PenLabels BorderLabels = new(PositionalKey + "border");
    private static readonly PenLabels AttackLabels = new(PositionalKey + "attack_range");
    private static readonly PenLabels GibbonRangeLabels = new(PositionalKey + "gibbon_range");
    private static readonly PenLabels PointLabels = new(PositionalKey + "player_point");

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly IRotationUiService? _rotationUiService;
    private readonly ICombatRoutineService? _combatRoutine;
    private readonly TankSupportBarInput? _tankSupport;
    private readonly HudEditModeService? _hudEditMode;
    private int _activeTab;

    private readonly string[] _tabLabels = new string[3];
    private readonly Action _drawLanguage;
    private readonly Action _drawAppearance;
    private readonly Action _drawCapsule;
    private readonly Action _drawTankSupport;
    private readonly Action _drawOverlayStyle;
    private readonly Action _drawPositionalHint;
    private readonly Action _drawPositionalRanges;
    private readonly Action _drawPositionalPoint;
    private readonly Action _drawPositionalModeOptions;
    private readonly Action _drawLanguageOptions;
    private readonly Action? _drawHudEditAction;

    private readonly Card _languageCard;
    private readonly Card _appearanceCard;
    private readonly Card _visibilityCard;
    private readonly OverlayVisibilitySelector _visibility = new();
    private readonly Card _capsuleCard;
    private readonly Card _tankSupportCard;
    private readonly Card _overlayStyleCard;
    private readonly Card _positionalHintCard;
    private readonly Card _positionalRangesCard;
    private readonly Card _positionalPointCard;

    private string? _cachedButtonLang;
    private string _glassResetLabel = string.Empty;
    private string _capsuleScaleLabel = string.Empty;
    private string _capsuleBackgroundAlphaLabel = string.Empty;
    private string _capsuleResetStyleLabel = string.Empty;
    private string _capsuleResetLabel = string.Empty;
    private string _capsulePreviewLabel = string.Empty;
    private string _overlayResetLabel = string.Empty;
    private string _overlayResetPositionsLabel = string.Empty;
    private string _tsIconSizeLabel = string.Empty;
    private string _tsBackgroundAlphaLabel = string.Empty;
    private string _tsResetPositionLabel = string.Empty;
    private readonly string[] _tsSlotLabels = new string[TankSupportBarSettings.SlotCount];
    private readonly string[] _tsRecordLabels = new string[TankSupportBarSettings.SlotCount];
    private readonly string[] _tsCancelLabels = new string[TankSupportBarSettings.SlotCount];
    private readonly string[] _tsClearLabels = new string[TankSupportBarSettings.SlotCount];
    private readonly (HotkeyChord Chord, string Text)[] _tsChordDescs = new (HotkeyChord, string)[TankSupportBarSettings.SlotCount];
    private readonly Action _resetDockIconSizeAction;
    private string _languageChosen = string.Empty;
    private bool _languageChanged;

    private bool _positionalSavePending;

    public InterfaceModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        ILocalization localization,
        IRotationUiService? rotationUiService = null,
        ICombatRoutineService? combatRoutine = null,
        TankSupportBarInput? tankSupport = null,
        HudEditModeService? hudEditMode = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _rotationUiService = rotationUiService;
        _combatRoutine = combatRoutine;
        _tankSupport = tankSupport;
        _hudEditMode = hudEditMode;

        _drawLanguage = DrawLanguageSection;
        _drawAppearance = DrawAppearanceSection;
        _drawCapsule = DrawCapsuleSection;
        _drawTankSupport = DrawTankSupportSection;
        _drawOverlayStyle = DrawOverlayStyleSection;
        _drawPositionalHint = DrawPositionalHintSection;
        _drawPositionalRanges = DrawPositionalRangesSection;
        _drawPositionalPoint = DrawPositionalPointSection;
        _drawPositionalModeOptions = DrawPositionalModeOptions;
        _drawCompactToggleOptions = DrawCompactToggleOptions;
        _drawLanguageOptions = DrawLanguageOptions;
        _drawHudEditAction = hudEditMode is null ? null : DrawHudEditHeaderAction;
        _resetDockIconSizeAction = () => { _configuration.DockIconSize = Configuration.DefaultDockIconSize; _configuration.Save(_pluginInterface); };

        _languageCard = new Card { Id = "interface-language", ContentsAction = _drawLanguage };
        _appearanceCard = new Card { Id = "interface-appearance", ContentsAction = _drawAppearance };
        _visibilityCard = new Card { Id = "interface-visibility", ContentsAction = DrawVisibilitySection };
        _capsuleCard = new Card { Id = "interface-capsule", ContentsAction = _drawCapsule };
        _tankSupportCard = new Card { Id = "interface-tank-support", ContentsAction = _drawTankSupport };
        _overlayStyleCard = new Card { Id = "interface-overlay-style", ContentsAction = _drawOverlayStyle };
        _positionalHintCard = new Card { Id = "interface-positional-hint", ContentsAction = _drawPositionalHint };
        _positionalRangesCard = new Card { Id = "interface-positional-ranges", ContentsAction = _drawPositionalRanges };
        _positionalPointCard = new Card { Id = "interface-positional-point", ContentsAction = _drawPositionalPoint };
    }

    public ModuleInfo Info { get; } = new("interface", "module.interface", ModuleOrder.Interface); // 界面

    public void OnSelected() { }

    public void OnDeselected() => SavePendingPositional();

    /// <summary>切换至指定页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, 2);

    public void DrawContent()
    {
        PageScaffold.DrawHeader(
            App.Loc("module.interface"), // 界面与 HUD
            App.Loc("interface.subtitle"), // 界面语言、毛玻璃效果、战斗浮层与身位辅助。
            _drawHudEditAction,
            rightActionWidthLogical: _drawHudEditAction is null ? 0f
                : IslandButton.Measure(HudEditLabel, IslandButtonKind.Primary).X / ImGuiHelpers.GlobalScale);

        _tabLabels[0] = App.Loc("interface.tab_general");    // 常规与效果
        _tabLabels[1] = App.Loc("interface.tab_overlay");    // 浮层与胶囊
        _tabLabels[2] = App.Loc("interface.tab_positional"); // 身位与辅助

        if (SegmentedTabs.Draw("##interface-tabs", _tabLabels, ref _activeTab))
            SettingSearch.Clear();
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##interface-page", _activeTab);
        UiLayout.Spacer();

        switch (_activeTab)
        {
            case 0:
                _languageCard.Draw();
                _appearanceCard.Draw();
                break;
            case 1:
                _visibilityCard.Draw();
                _capsuleCard.Draw();
                _tankSupportCard.Draw();
                _overlayStyleCard.Draw();
                break;
            default:
                _positionalHintCard.Draw();
                _positionalRangesCard.Draw();
                _positionalPointCard.Draw();
                break;
        }

        // 调色盘内有独立活动项，等编辑结束后再写盘。
        if (!ImGui.IsAnyItemActive())
            SavePendingPositional();
    }

    private string HudEditLabel => _hudEditMode?.IsActive == true
        ? App.Loc("hud_edit.done") // 完成并锁定
        : App.Loc("hud_edit.enter"); // HUD 布局编辑

    private void DrawHudEditHeaderAction()
    {
        if (_hudEditMode is null)
            return;

        if (IslandButton.Draw("##interface-hud-edit", HudEditLabel, IslandButtonKind.Primary, UiColors.Accent()))
            _hudEditMode.Toggle();
        SettingSearch.MarkLastItem("hud_edit.enter");
    }

    // ════════════════════════════════════════════════════════════
    //  页签 0：常规与效果
    // ════════════════════════════════════════════════════════════

    private void EnsureButtonLabels()
    {
        var lang = _localization.CurrentLanguage;
        if (string.Equals(_cachedButtonLang, lang, StringComparison.Ordinal))
            return;

        _cachedButtonLang = lang;
        _glassResetLabel = $"{App.Loc("config.glass_reset")}##cfg-glass-reset"; // 恢复默认
        _capsuleScaleLabel = $"{App.Loc("interface.capsule_scale")}##interface-capsule-scale"; // 胶囊大小
        _capsuleBackgroundAlphaLabel = $"{App.Loc("interface.capsule_background_alpha")}##interface-capsule-bg-alpha"; // 背景不透明度
        _capsuleResetStyleLabel = $"{App.Loc("interface.capsule_reset_style")}##interface-capsule-reset-style"; // 恢复默认外观
        _capsuleResetLabel = $"{App.Loc("interface.capsule_reset_position")}##interface-capsule-reset"; // 重置胶囊位置
        _capsulePreviewLabel = $"{App.Loc("interface.capsule_activity_preview")}##interface-capsule-activity-preview"; // 预览决策提示
        _overlayResetLabel = $"{App.Loc("config.overlay_style_reset")}##cfg-style-reset"; // 恢复内置默认
        _overlayResetPositionsLabel = $"{App.Loc("config.overlay_reset_positions")}##cfg-overlay-reset-pos"; // 重置浮窗位置
        _tsIconSizeLabel = $"{SettingSearch.Label("interface.tank_support_icon_size")}##ts-icon-size"; // 图标大小
        _tsBackgroundAlphaLabel = $"{SettingSearch.Label("interface.tank_support_background")}##ts-background-alpha"; // 背景不透明度
        _tsResetPositionLabel = $"{App.Loc("interface.tank_support_reset_position")}##ts-reset-position"; // 恢复默认位置
        var bindText = App.Loc("interface.tank_support_bind"); // 录制
        var cancelText = App.Loc("interface.tank_support_cancel"); // 取消
        var clearText = App.Loc("interface.tank_support_clear"); // 清除
        for (var i = 0; i < TankSupportBarSettings.SlotCount; i++)
        {
            var slot = (byte)(TankSupportBarSettings.FirstSlot + i);
            _tsSlotLabels[i] = App.Loc("interface.tank_support_slot", slot); // {0} 号位
            _tsRecordLabels[i] = $"{bindText}##ts-record-{slot}";
            _tsCancelLabels[i] = $"{cancelText}##ts-record-{slot}";
            _tsClearLabels[i] = $"{clearText}##ts-clear-{slot}";
            _tsChordDescs[i] = default;
        }
    }

    // 界面语言：只改插件自己的文案，不动游戏语言。默认跟随游戏客户端（Dalamud `UiLanguage`）；
    private void DrawLanguageSection()
    {
        _languageChosen = _configuration.UiLanguage;
        _languageChanged = false;
        SettingRow.Combo(
            "iface-language",
            SettingSearch.Label("config.language_section"), // 界面语言
            LanguageLabel(_languageChosen),
            _drawLanguageOptions,
            description: App.Loc("config.language_hint")); // 仅改变插件界面语言，默认跟随游戏客户端。

        if (!_languageChanged)
            return;

        _configuration.Save(_pluginInterface);
        _localization.Reload();
    }

    private void DrawLanguageOptions()
    {
        _languageChanged |= DrawLanguageOption(string.Empty, _languageChosen); // 跟随系统
        _languageChanged |= DrawLanguageOption("zh-CN", _languageChosen); // 中文（简体）
        _languageChanged |= DrawLanguageOption("en", _languageChosen); // English
    }

    // 界面效果：统一使用 SettingRow 双栏对齐排布。
    private void DrawAppearanceSection()
    {
        UiText.Label(SettingSearch.Label("config.appearance_section")); // 界面效果
        UiLayout.Divider();

        if (SettingRow.Toggle("iface-dock-show", SettingSearch.Label("config.dock_icon_show"), _configuration.ShowDockIcon, out var nextDockShow,
                description: App.Loc("config.dock_icon_show_hint"))) // 显示主窗口悬浮图标
        {
            _configuration.ShowDockIcon = nextDockShow;
            _configuration.Save(_pluginInterface);
        }

        if (_configuration.ShowDockIcon || SettingSearch.IsTarget("config.dock_icon_size"))
            DrawDockIconSize();

        if (SettingRow.Toggle("iface-sim-press", SettingSearch.Label("combat.simulate_hotbar_press"), _configuration.CombatRoutine.SimulateHotbarPress, out var nextSimPress,
                description: App.Loc("combat.simulate_hotbar_press_hint"))) // 热键栏模拟按键效果
        {
            _configuration.CombatRoutine.SimulateHotbarPress = nextSimPress;
            _configuration.Save(_pluginInterface);
        }

        if (SettingRow.Toggle("iface-keep-in", SettingSearch.Label("config.keep_windows_in_screen"), _configuration.KeepWindowsInScreen, out var nextKeepIn,
                description: App.Loc("config.keep_windows_in_screen_hint"))) // 窗口始终保持在屏幕内
        {
            _configuration.KeepWindowsInScreen = nextKeepIn;
            UiWindow.KeepInViewport = nextKeepIn;
            _configuration.Save(_pluginInterface);
        }

        EnsureButtonLabels();
        if (SettingRow.Toggle("iface-glass", SettingSearch.Label("config.glass_effect"), _configuration.GlassEffect, out var nextGlass,
                description: App.Loc("config.glass_effect_hint"))) // 毛玻璃背景与鼠标光
        {
            _configuration.GlassEffect = nextGlass;
            UiGlass.Enabled = nextGlass;
            _configuration.Save(_pluginInterface);
        }

        if (!_configuration.GlassEffect && !InterfaceSearchItems.ShowGlassDetails)
            return;

        var window = _configuration.GlassOpacity;
        if (OpacitySlider("iface-glass-win", SettingSearch.Label("config.glass_opacity"), ref window, out var windowEdited)) // 窗口不透明度
        {
            _configuration.GlassOpacity = window;
            UiGlass.Opacity = window;
        }

        var panel = _configuration.GlassPanelOpacity;
        if (OpacitySlider("iface-glass-panel", SettingSearch.Label("config.glass_panel_opacity"), ref panel, out var panelEdited)) // 浮层不透明度
        {
            _configuration.GlassPanelOpacity = panel;
            UiGlass.PanelOpacity = panel;
        }

        var card = _configuration.GlassCardOpacity;
        if (OpacitySlider("iface-glass-card", SettingSearch.Label("config.glass_card_opacity"), ref card, out var cardEdited)) // 卡片不透明度
        {
            _configuration.GlassCardOpacity = card;
            UiGlass.CardOpacity = card;
        }

        var blur = Math.Clamp(_configuration.GlassBlur, 0f, UiGlass.MaxBlur);
        if (SettingRow.SliderFloat("iface-glass-blur", SettingSearch.Label("config.glass_blur"), ref blur, 0f, UiGlass.MaxBlur,
                out var blurEdited, "%.1f", description: App.Loc("config.glass_blur_hint"))) // 模糊程度
        {
            _configuration.GlassBlur = blur;
            UiGlass.Blur = blur;
        }
        if (windowEdited || panelEdited || cardEdited || blurEdited)
            _configuration.Save(_pluginInterface);

        UiLayout.Spacer();
        if (ScaledButton.Draw(_glassResetLabel))
        {
            _configuration.GlassOpacity = UiGlass.WindowSurfaceAlpha;
            _configuration.GlassPanelOpacity = UiGlass.PanelSurfaceAlpha;
            _configuration.GlassCardOpacity = UiGlass.CardSurfaceAlpha;
            _configuration.GlassBlur = UiGlass.DefaultBlur;
            UiGlass.Opacity = _configuration.GlassOpacity;
            UiGlass.PanelOpacity = _configuration.GlassPanelOpacity;
            UiGlass.CardOpacity = _configuration.GlassCardOpacity;
            UiGlass.Blur = _configuration.GlassBlur;
            _configuration.Save(_pluginInterface);
        }
    }

    private void DrawDockIconSize()
    {
        var size = _configuration.DockIconSize;
        if (SettingRow.SliderInt(
                "iface-dock-size",
                SettingSearch.Label("config.dock_icon_size"), // 悬浮图标大小
                ref size,
                Configuration.MinDockIconSize,
                Configuration.MaxDockIconSize,
                out var sizeEdited,
                description: App.Loc("config.dock_icon_size_hint"),
                onReset: size != Configuration.DefaultDockIconSize ? _resetDockIconSizeAction : null,
                resetTooltip: App.Loc("config.dock_icon_reset"))) // 重置大小
        {
            _configuration.DockIconSize = size;
        }
        if (sizeEdited)
            _configuration.Save(_pluginInterface);
    }

    // 一条不透明度滑杆（按百分比显示）：拖动时当帧生效，松手才落盘。返回这一帧值是否变了。
    private static bool OpacitySlider(string id, string label, ref float value, out bool deactivatedAfterEdit)
    {
        var percent = Math.Clamp(value, UiGlass.MinOpacity, 1f) * 100f;
        var changed = SettingRow.SliderFloat(id, label, ref percent, UiGlass.MinOpacity * 100f, 100f,
            out deactivatedAfterEdit, "%.0f%%", description: App.Loc("config.glass_opacity_hint")); // 数值越低越透明；文字看不清时可适当调高。
        if (changed)
            value = percent / 100f;
        return changed;
    }

    private bool DrawLanguageOption(string code, string chosen)
    {
        if (!UiSelect.Selectable(LanguageLabel(code), string.Equals(chosen, code, StringComparison.Ordinal)))
            return false;
        _configuration.UiLanguage = code;
        return true;
    }

    // 语言名用各自语言显示：中文界面看到「中文（简体）」，英文界面看到「Chinese (Simplified)」。
    // 手工改配置写进来的未知语言码原样显示，不假装它等于「跟随系统」。
    private static string LanguageLabel(string code) => code switch
    {
        "" => App.Loc("config.language_follow_system"), // 跟随系统
        "zh-CN" => App.Loc("config.language_zh"), // 中文（简体）
        "en" => App.Loc("config.language_en"), // English
        _ => code
    };

    // ════════════════════════════════════════════════════════════
    //  页签 1：浮层与胶囊
    // ════════════════════════════════════════════════════════════

    private void DrawVisibilitySection()
    {
        UiText.Label(SettingSearch.Label("interface.visibility_section"));
        UiText.Wrapped(App.Loc("interface.visibility_hint"));

        var settings = _configuration.OverlayVisibility;
        var radar = _configuration.Mechanics.Radar;
        var changed = false;
        settings.Controls = _visibility.Draw("interface.visibility_controls", settings.Controls, ref changed);
        settings.Hotkeys = _visibility.Draw("interface.visibility_hotkeys", settings.Hotkeys, ref changed);
        settings.Capsule = _visibility.Draw("interface.visibility_capsule", settings.Capsule, ref changed);
        settings.TankSupportBar = _visibility.Draw("interface.visibility_tank", settings.TankSupportBar, ref changed);
        radar.Visibility = _visibility.Draw("interface.visibility_radar", radar.Visibility, ref changed);
        var hideDuringQuestEvent = settings.HideDuringQuestEvent;
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.visibility_hide_quest_event"), ref hideDuringQuestEvent))
        {
            settings.HideDuringQuestEvent = hideDuringQuestEvent;
            changed = true;
        }
        if (changed)
            _configuration.Save(_pluginInterface);
    }

    // 状态胶囊属于宿主，所有职业共用；若当前有活跃 ACR 会话则通过会话更新并立即落盘。
    private void DrawCapsuleSection()
    {
        UiText.Label(SettingSearch.Label("interface.capsule_section")); // 状态胶囊
        UiText.Wrapped(App.Loc("interface.capsule_hint")); // 控制战斗状态胶囊的显示与位置（全职业共用）。

        EnsureButtonLabels();
        var session = _rotationUiService?.Current;
        var shared = _configuration.StatusCapsule;
        var visible = session?.OverlayLayout.CapsuleVisible ?? shared?.Visible ?? true;
        var positionLocked = session?.OverlayLayout.CapsulePositionLocked ?? shared?.PositionLocked ?? false;
        var compact = session?.OverlayLayout.CapsuleCompact ?? shared?.Compact ?? false;
        var compactHidesOverlays = session?.OverlayLayout.CapsuleCompactHidesOverlays ?? shared?.CompactHidesOverlays ?? false;
        var activityVisible = session?.OverlayLayout.CapsuleActivityVisible ?? shared?.ActivityCapsuleVisible ?? true;

        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_visible"), ref visible)) // 显示状态胶囊
        {
            var next = visible;
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleVisible(layout, next),
                settings => settings with { Visible = next });
        }

        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_position_locked"), ref positionLocked)) // 锁定位置
        {
            var next = positionLocked;
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsulePositionLocked(layout, next),
                settings => settings with { PositionLocked = next });
        }
        UiTooltip.ForLast(App.Loc("interface.capsule_position_locked_hint")); // 禁止普通拖动；HUD 布局编辑和重置位置仍可显式调整。

        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_compact"), ref compact)) // 精简模式
        {
            var next = compact;
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleCompact(layout, next),
                settings => settings with { Compact = next });
        }
        UiTooltip.ForLast(App.Loc("interface.capsule_compact_hint")); // 选择精简时显示的功能。状态图标和展开按钮始终保留。
        if (compact)
            DrawCompactItems(session?.OverlayLayout.CapsuleCompactItems ?? shared?.CompactItems ?? CompactCapsuleItems.Default);
        if (compact || SettingSearch.IsTarget("interface.capsule_toggle") || SettingSearch.IsTarget("interface.capsule_gauge")
            || SettingSearch.IsTarget("interface.capsule_mechanic") || SettingSearch.IsTarget("interface.capsule_target_hints"))
            DrawCompactFieldOptions(session);

        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_compact_hide_overlays"), ref compactHidesOverlays)) // 精简模式隐藏其他浮层
        {
            var next = compactHidesOverlays;
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleCompactHidesOverlays(layout, next),
                settings => settings with { CompactHidesOverlays = next });
        }
        UiTooltip.ForLast(App.Loc("combat.capsule_compact_hide_overlays_tip")); // 收成精简模式时一并隐藏其他浮层与独立面板，展开后恢复。

        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_activity_visible"), ref activityVisible)) // 显示实时决策提示
        {
            var next = activityVisible;
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleActivityVisible(layout, next),
                settings => settings with { ActivityCapsuleVisible = next });
        }
        UiTooltip.ForLast(App.Loc("interface.capsule_activity_visible_hint")); // 有宿主或 ACR 内部操作时，在状态胶囊下方短暂弹出提示（无操作时自动收起）。

        var capsuleScale = StatusCapsuleSettings.NormalizeScale(session?.OverlayLayout.CapsuleScale ?? shared?.Scale ?? StatusCapsuleSettings.DefaultScale);
        var scalePercent = capsuleScale * 100f;
        SettingSearch.Mark("interface.capsule_scale");
        if (UiInput.SliderFloat(_capsuleScaleLabel, ref scalePercent,
                StatusCapsuleSettings.MinScale * 100f, StatusCapsuleSettings.MaxScale * 100f, "%.0f%%")) // 胶囊大小
        {
            var nextScale = StatusCapsuleSettings.NormalizeScale(scalePercent / 100f);
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleScale(layout, nextScale),
                settings => settings with { Scale = nextScale },
                saveNow: false);
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            FlushCapsuleSave();
        UiTooltip.ForLast(App.Loc("interface.capsule_scale_hint")); // 按比例缩放状态胶囊与实时决策提示，不影响快捷与设置面板。

        var bgAlpha = StatusCapsuleSettings.NormalizeBackgroundAlpha(
            session?.OverlayLayout.CapsuleBackgroundAlpha ?? shared?.BackgroundAlpha ?? StatusCapsuleSettings.DefaultBackgroundAlpha);
        var bgAlphaPercent = bgAlpha * 100f;
        SettingSearch.Mark("interface.capsule_background_alpha");
        if (UiInput.SliderFloat(_capsuleBackgroundAlphaLabel, ref bgAlphaPercent,
                StatusCapsuleSettings.MinBackgroundAlpha * 100f, StatusCapsuleSettings.MaxBackgroundAlpha * 100f, "%.0f%%")) // 背景不透明度
        {
            var nextAlpha = StatusCapsuleSettings.NormalizeBackgroundAlpha(bgAlphaPercent / 100f);
            UpdateCapsule(
                layout => OverlayLayoutEdit.SetCapsuleBackgroundAlpha(layout, nextAlpha),
                settings => settings with { BackgroundAlpha = nextAlpha },
                saveNow: false);
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            FlushCapsuleSave();
        UiTooltip.ForLast(App.Loc("interface.capsule_background_alpha_hint")); // 调节状态胶囊与实时决策提示的背景不透明度，0% 为全透明背景。

        if (ScaledButton.Draw(_capsuleResetLabel))
        {
            UpdateCapsule(
                static layout => OverlayLayoutEdit.SetCapsulePosition(layout, float.NaN, float.NaN),
                static settings => settings with { X = null, Y = null });
        }
        UiTooltip.ForLast(App.Loc("interface.capsule_reset_position_hint")); // 恢复到屏幕顶部居中。

        UiLayout.SameLine();
        if (ScaledButton.Draw(_capsuleResetStyleLabel))
        {
            UpdateCapsule(
                static layout => OverlayLayoutEdit.SetCapsuleBackgroundAlpha(
                    OverlayLayoutEdit.SetCapsuleScale(layout, StatusCapsuleSettings.DefaultScale),
                    StatusCapsuleSettings.DefaultBackgroundAlpha),
                static settings => settings with
                {
                    Scale = StatusCapsuleSettings.DefaultScale,
                    BackgroundAlpha = StatusCapsuleSettings.DefaultBackgroundAlpha,
                });
        }
        UiTooltip.ForLast(App.Loc("interface.capsule_reset_style_hint")); // 将胶囊大小与背景不透明度恢复为默认值。

        if (_combatRoutine is not null)
        {
            UiLayout.SameLine();
            if (ScaledButton.Draw(_capsulePreviewLabel))
                _combatRoutine.TriggerActivityPreview();
            UiTooltip.ForLast(App.Loc("interface.capsule_activity_preview_hint")); // 触发一条示例提示，预览胶囊下方弹出效果。
        }
    }

    private void DrawCompactItems(CompactCapsuleItems items)
    {
        using var id = ImRaii.PushId("capsule-compact-items");
        using var indent = UiLayout.Indent();
        ImGui.AlignTextToFramePadding(); // 让标签与同行首个复选框基线对齐。
        UiText.Label(App.Loc("interface.capsule_compact_items")); // 精简时显示
        var before = items;
        DrawCompactItem(ref items, CompactCapsuleItems.StatusText, App.Loc("interface.capsule_compact_status")); // 状态文字
        DrawCompactItem(ref items, CompactCapsuleItems.AcrName, App.Loc("interface.capsule_compact_acr")); // ACR 名称
        DrawCompactItem(ref items, CompactCapsuleItems.Toggle, App.Loc("interface.capsule_compact_toggle")); // 运行 / 暂停
        DrawCompactItem(ref items, CompactCapsuleItems.Stop, App.Loc("combat.state_stop")); // 停止
        DrawCompactItem(ref items, CompactCapsuleItems.ProactiveAttack, App.Loc("combat.proactive_attack")); // 主动攻击
        DrawCompactItem(ref items, CompactCapsuleItems.Quick, App.Loc("combat.capsule_quick")); // 快捷
        DrawCompactItem(ref items, CompactCapsuleItems.Settings, App.Loc("combat.capsule_all_settings")); // 全部设置
        if (items != before)
            SaveCompactItems(items);
    }

    private static void DrawCompactItem(ref CompactCapsuleItems items, CompactCapsuleItems item, string label)
    {
        var style = ImGui.GetStyle();
        var width = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(label).X;
        if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + width <= ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X)
            UiLayout.SameLine();
        var visible = (items & item) != 0;
        if (ConfigCheckbox.Draw(label, ref visible))
            items ^= item;
    }

    private void SaveCompactItems(CompactCapsuleItems items)
        => UpdateCapsule(
            layout => OverlayLayoutEdit.SetCapsuleCompactItems(layout, items),
            settings => settings with { CompactItems = items });

    private void UpdateCapsule(
        Func<OverlayLayout, OverlayLayout> mutateLayout,
        Func<StatusCapsuleSettings, StatusCapsuleSettings> mutateSettings,
        bool saveNow = true)
    {
        if (_rotationUiService?.Current is { } session)
        {
            var mutated = mutateLayout(session.OverlayLayout);
            if (!saveNow && _rotationUiService is RotationUiService concrete)
            {
                concrete.ApplyCapsulePreview(mutated);
                return;
            }

            session.ApplyOverlayLayout(mutated);
            _rotationUiService.FlushCapsuleSettings();
            return;
        }

        var current = _configuration.StatusCapsule ?? new StatusCapsuleSettings();
        _configuration.StatusCapsule = mutateSettings(current).Normalize();
        if (saveNow)
            _configuration.Save(_pluginInterface);
    }

    private void FlushCapsuleSave()
    {
        if (_rotationUiService is not null)
        {
            _rotationUiService.FlushHostOverlaySettings();
            return;
        }

        _configuration.Save(_pluginInterface);
    }

    // 坦克支援减热键栏：启用、外观、位置与 7 个槽位键位，四坦共用一份配置。
    private void DrawTankSupportSection()
    {
        var settings = _configuration.TankSupportBar ??= new TankSupportBarSettings();
        settings.Normalize();

        UiText.Label(SettingSearch.Label("interface.tank_support_section")); // 支援减热键栏
        UiText.Wrapped(App.Loc("interface.tank_support_hint")); // 为四个坦克职业显示小队 2–8 号位的支援技能；四个职业共用同一套布局与热键。

        var enabled = settings.Enabled;
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.tank_support_enable"), ref enabled)) // 显示支援减热键栏
        {
            settings.Enabled = enabled;
            _configuration.Save(_pluginInterface);
        }
        UiTooltip.ForLast(App.Loc("interface.tank_support_enable_hint")); // 仅在骑士、战士、暗黑骑士、绝枪战士且非 PvP 时显示。

        EnsureButtonLabels();
        var iconSize = settings.IconSize;
        if (UiInput.SliderFloat(_tsIconSizeLabel, ref iconSize,
                TankSupportBarSettings.MinIconSize, TankSupportBarSettings.MaxIconSize, "%.0f")) // 图标大小
            settings.IconSize = iconSize;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var locked = settings.Locked;
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.tank_support_lock"), ref locked)) // 锁定位置
        {
            settings.Locked = locked;
            _configuration.Save(_pluginInterface);
        }

        var background = settings.BackgroundAlpha * 100f;
        if (UiInput.SliderFloat(_tsBackgroundAlphaLabel, ref background,
                0f, 100f, "%.0f%%")) // 背景不透明度
            settings.BackgroundAlpha = Math.Clamp(background / 100f, 0f, 1f);
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        if (ScaledButton.Draw(_tsResetPositionLabel)) // 恢复默认位置
        {
            settings.X = null;
            settings.Y = null;
            _configuration.Save(_pluginInterface);
        }
        UiTooltip.ForLast(App.Loc("interface.tank_support_reset_hint")); // 回到屏幕左侧的默认位置。

        UiText.Label(SettingSearch.Label("interface.tank_support_bindings")); // 槽位热键
        UiText.Wrapped(App.Loc("interface.tank_support_bindings_hint")); // 四个坦克共用；录制时按 Esc 取消。

        for (var i = 0; i < TankSupportBarSettings.SlotCount; i++)
        {
            var slot = (byte)(TankSupportBarSettings.FirstSlot + i);
            var slotId = InterfaceSearchItems.SlotId(i);
            if (SettingSearch.IsTarget(slotId))
                SettingSearch.Mark(slotId, ImGui.GetCursorScreenPos(), 26f * ImGuiHelpers.GlobalScale);
            using (ImRaii.PushId(slotId))
            {
                UiText.Label(_tsSlotLabels[i]); // {0} 号位
                ImGui.SameLine();
                var recording = _tankSupport is { IsRecording: true } && _tankSupport.RecordingSlot == slot;
                var chord = settings.GetChord(i);
                string text;
                if (recording)
                {
                    text = App.Loc("interface.tank_support_recording"); // 等待输入…
                }
                else if (chord.KeyCode > 0)
                {
                    if (_tsChordDescs[i].Chord != chord || string.IsNullOrEmpty(_tsChordDescs[i].Text))
                        _tsChordDescs[i] = (chord, HotkeyFormatter.Describe(chord));
                    text = _tsChordDescs[i].Text;
                }
                else
                {
                    text = App.Loc("interface.tank_support_unbound"); // 未绑定
                }
                if (chord.KeyCode > 0 || recording)
                    UiText.Label(text);
                else
                    UiText.Disabled(text);
                ImGui.SameLine();
                var recordLabel = recording ? _tsCancelLabels[i] : _tsRecordLabels[i];
                if (_tankSupport is not null && ScaledButton.Draw(recordLabel, 64f, 26f))
                {
                    if (recording)
                        _tankSupport.CancelRecording();
                    else
                        _tankSupport.BeginRecording(slot);
                }
                ImGui.SameLine();
                if (ScaledButton.Draw(_tsClearLabels[i], 56f, 26f)) // 清除
                {
                    settings.ClearBinding(i);
                    _configuration.Save(_pluginInterface);
                }
            }
        }
    }

    // ACR 全局外观与浮窗位置：AI 控制、AI 热键浮窗的位置与外观由全部 ACR 共用，修改后立即生效并由宿主统一持久化。
    private void DrawOverlayStyleSection()
    {
        var defaults = _configuration.OverlayStyle ??= new OverlayStyleDefaults();
        defaults.Normalize(); // 钳回合法区间，坏值不进入绘制与比较。
        UiText.Label(SettingSearch.Label("config.overlay_style_section")); // ACR外观样式
        UiText.Wrapped(App.Loc("config.overlay_style_hint")); // AI 控制、AI 热键浮窗的位置与外观由全部 ACR 共用，修改后立即生效。

        // 默认主色：RGB 取色器，与浮层外观页的主色是同一个字段。
        var accent = defaults.AccentColor;
        var color = new Vector3((float)accent[0], (float)accent[1], (float)accent[2]);
        if (UiInput.Color(SettingSearch.Label("combat.overlay_accent"), ref color)) // 主色
        {
            defaults.AccentColor = [color.X, color.Y, color.Z];
            _rotationUiService?.SyncCurrentOverlay();
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        // 尺寸与背景：区间与浮层外观页共用 OverlayLayoutLimits，不会写歪。
        var iconSize = defaults.IconSize;
        if (UiInput.SliderFloat(SettingSearch.Label("combat.hub_icon_size"), ref iconSize,
                OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize, "%.0f")) // 热键图标尺寸
        {
            defaults.IconSize = iconSize;
            _rotationUiService?.SyncCurrentOverlay();
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var pillHeight = defaults.PillHeight;
        if (UiInput.SliderFloat(SettingSearch.Label("combat.hub_pill_height"), ref pillHeight,
                OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight, "%.0f")) // 开关胶囊高度
        {
            defaults.PillHeight = pillHeight;
            _rotationUiService?.SyncCurrentOverlay();
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var itemSpacing = defaults.ItemSpacing;
        if (UiInput.SliderFloat(SettingSearch.Label("combat.hub_item_spacing"), ref itemSpacing,
                OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing, "%.0f")) // 浮层项间距
        {
            defaults.ItemSpacing = itemSpacing;
            _rotationUiService?.SyncCurrentOverlay();
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        var paneAlpha = (float)defaults.PaneAlpha;
        if (UiInput.SliderFloat(SettingSearch.Label("combat.overlay_alpha"), ref paneAlpha,
                (float)OverlayLayoutLimits.MinAlpha, (float)OverlayLayoutLimits.MaxAlpha, "%.2f")) // 背景不透明度
        {
            defaults.PaneAlpha = paneAlpha;
            if (_configuration.SharedOverlay is { } shared)
                _configuration.SharedOverlay = shared.WithAllAlpha(paneAlpha);
            _rotationUiService?.SyncCurrentOverlay();
        }
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configuration.Save(_pluginInterface);

        EnsureButtonLabels();
        var hideTitleWhenLocked = defaults.HideTitleWhenLocked;
        if (ConfigCheckbox.Draw(SettingSearch.Label("combat.hub_hide_title_when_locked"), ref hideTitleWhenLocked)) // 锁定时隐藏标题栏
        {
            defaults.HideTitleWhenLocked = hideTitleWhenLocked;
            _rotationUiService?.SyncCurrentOverlay();
            _configuration.Save(_pluginInterface);
        }

        var paneTitles = defaults.PaneTitles;
        if (ConfigCheckbox.Draw(App.Loc("combat.hub_pane_titles"), ref paneTitles)) // 显示浮层标题
        {
            defaults.PaneTitles = paneTitles;
            _rotationUiService?.SyncCurrentOverlay();
            _configuration.Save(_pluginInterface);
        }
        SettingSearch.MarkLastItem("combat.hub_pane_titles");

        UiLayout.SameLine(); // 显示浮层标题与鼠标穿透同一行
        var clickthrough = defaults.Clickthrough;
        if (ConfigCheckbox.Draw(App.Loc("combat.overlay_clickthrough"), ref clickthrough)) // 鼠标穿透
        {
            defaults.Clickthrough = clickthrough;
            _rotationUiService?.SyncCurrentOverlay();
            _configuration.Save(_pluginInterface);
        }
        SettingSearch.MarkLastItem("combat.overlay_clickthrough");
        UiTooltip.ForLast(App.Loc("combat.overlay_clickthrough_hint")); // 开启后鼠标直接穿透浮层，按钮无法点击、窗格无法拖动；调整位置前请先关闭。

        if (ScaledButton.Draw(_overlayResetLabel))
        {
            defaults.ResetToBuiltInDefaults();
            if (_configuration.SharedOverlay is { } shared)
                _configuration.SharedOverlay = shared.WithAllAlpha(OverlayLayoutLimits.DefaultPaneAlpha);
            _rotationUiService?.SyncCurrentOverlay();
            _configuration.Save(_pluginInterface);
        }

        UiLayout.SameLine(); // 与「恢复内置默认」同一行
        if (ScaledButton.Draw(_overlayResetPositionsLabel))
            ResetSharedOverlayPositions();
    }

    private void ResetSharedOverlayPositions()
    {
        _configuration.SharedOverlay = _configuration.SharedOverlay?.WithResetPositions();
        if (_rotationUiService?.Current is { } session)
        {
            var current = session.OverlayLayout;
            var viewport = ImGui.GetMainViewport();
            var placed = new List<OverlayPaneLayout>(current.Panes.Count);
            for (var i = 0; i < current.Panes.Count; i++)
            {
                var pane = current.Panes[i];
                var pos = OverlayGrid.NextPanePosition(placed, viewport.Pos, viewport.Size);
                placed.Add(pane with { X = pos.X, Y = pos.Y });
                current = OverlayLayoutEdit.Recentre(current, pane.PaneKey, pos);
            }
            session.ApplyOverlayLayout(current);
            _rotationUiService.FlushHostOverlaySettings();
            return;
        }

        _configuration.Save(_pluginInterface);
    }

    // ════════════════════════════════════════════════════════════
    //  页签 2：身位与辅助
    // ════════════════════════════════════════════════════════════

    private MeleePositionalStyle PositionalStyle => _configuration.CombatRoutine.MeleePositionalStyle;

    private void DrawPositionalHintSection()
    {
        var style = PositionalStyle;
        UiText.Label(SettingSearch.Label(PositionalKey + "section_hint")); // 身位提示

        var showPositional = _configuration.CombatRoutine.ShowMeleePositionalIndicator;
        if (ConfigCheckbox.Draw(SettingSearch.Label("combat.show_melee_positional_indicator"), ref showPositional)) // 近战身位提示器
        {
            _configuration.CombatRoutine.ShowMeleePositionalIndicator = showPositional;
            _configuration.Save(_pluginInterface);
        }
        UiTooltip.ForLast(App.Loc("combat.show_melee_positional_indicator_hint")); // 身位提示器的显示条件

        UiLayout.Divider();

        using var width = UiLayout.WithItemWidth(PositionalItemWidth);
        UiSelect.Combo(SettingSearch.Label(PositionalKey + "style"), ModeLabel(style.Mode), _drawPositionalModeOptions); // 身位提示样式
        var size = style.SizeScale * 100f;
        if (UiInput.SliderFloat(SettingSearch.Label(PositionalKey + "size"), ref size, // 身位提示大小
                MeleePositionalStyle.MinSizeScale * 100f, MeleePositionalStyle.MaxSizeScale * 100f, "%.0f%%"))
        {
            style.SizeScale = size / 100f;
            _positionalSavePending = true;
        }

        style.LineThickness = DrawThickness(PositionalKey + "thickness", style.LineThickness); // 线条粗细
        if (TryEditColor(PositionalKey + "aligned_color", style.Tint(true), out var aligned)) // 已到位颜色
            style.AlignedColor = aligned;
        style.AlignedOpacity = DrawOpacity(PositionalKey + "aligned_opacity", style.AlignedOpacity); // 已到位不透明度
        if (TryEditColor(PositionalKey + "adjust_color", style.Tint(false), out var adjust)) // 需调整颜色
            style.AdjustColor = adjust;
        style.AdjustOpacity = DrawOpacity(PositionalKey + "adjust_opacity", style.AdjustOpacity); // 需调整不透明度
        DrawPen(BorderLabels, style.Border); // 独立边框
    }

    private void DrawPositionalRangesSection()
    {
        var style = PositionalStyle;
        using var width = UiLayout.WithItemWidth(PositionalItemWidth);
        UiText.Label(SettingSearch.Label(PositionalKey + "section_ranges")); // 辅助范围
        DrawPen(AttackLabels, style.AttackRange, PositionalKey + "attack_range_hint"); // 显示目标攻击范围
        var showDistance = SettingSearch.IsTarget(PositionalKey + "gibbon_range_extra_distance");
        if (style.AttackRange.Enabled || showDistance || SettingSearch.IsTarget(GibbonRangeLabels.Toggle) || GibbonRangeLabels.ShowDetails)
        {
            using var gibbonIndent = UiLayout.Indent();
            DrawPen(GibbonRangeLabels, style.GibbonRange, PositionalKey + "gibbon_range_hint", indentChildren: false); // 显示长臂猿范围
            if (style.GibbonRange.Enabled || showDistance)
            {
                var extraDistance = style.GibbonRangeExtraDistance;
                if (UiInput.SliderFloat(SettingSearch.Label(PositionalKey + "gibbon_range_extra_distance"), ref extraDistance, 0f,
                        MeleePositionalStyle.MaxGibbonRangeExtraDistance, "%.1f")) // 增加距离
                {
                    style.GibbonRangeExtraDistance = extraDistance;
                    _positionalSavePending = true;
                }
            }
        }

        style.RangeRingAtPlayerHeight = DrawSwitch(PositionalKey + "range_ring_self_height", style.RangeRingAtPlayerHeight,
            PositionalKey + "range_ring_self_height_hint"); // 以自身高度绘制范围圈
        style.HideRangeRingsForRanged = DrawSwitch(PositionalKey + "range_ring_hide_ranged", style.HideRangeRingsForRanged,
            PositionalKey + "range_ring_hide_ranged_hint"); // 远程职业不显示范围圈
    }

    private void DrawPositionalPointSection()
    {
        var style = PositionalStyle;
        using var width = UiLayout.WithItemWidth(PositionalItemWidth);
        UiText.Label(SettingSearch.Label(PositionalKey + "section_point")); // 玩家判定
        DrawPen(PointLabels, style.PlayerPoint); // 显示玩家判定点
        if (style.PlayerPoint.Enabled || SettingSearch.IsTarget(PositionalKey + "player_point_combat_only")
            || SettingSearch.IsTarget(PositionalKey + "player_point_auto_color"))
        {
            using var indent = UiLayout.Indent();
            style.PlayerPointCombatOnly = DrawSwitch(PositionalKey + "player_point_combat_only", style.PlayerPointCombatOnly); // 仅在战斗中显示
            style.PlayerPointAutoColor = DrawSwitch(PositionalKey + "player_point_auto_color", style.PlayerPointAutoColor,
                PositionalKey + "player_point_auto_color_hint"); // 自动改变颜色
        }

        UiLayout.Divider();
        if (ScaledButton.Draw(App.Loc(PositionalKey + "reset"))) // 恢复身位提示默认样式
        {
            _configuration.CombatRoutine.MeleePositionalStyle = new MeleePositionalStyle();
            _positionalSavePending = true;
        }
    }

    // 词条名只在初始化时组合，翻译仍按当前语言读取。
    private sealed class PenLabels(string key)
    {
        internal string Toggle { get; } = key;
        internal string Color { get; } = key + "_color";
        internal string Opacity { get; } = key + "_opacity";
        internal string Thickness { get; } = key + "_thickness";
        internal bool ShowDetails => SettingSearch.IsTarget(Color) || SettingSearch.IsTarget(Opacity) || SettingSearch.IsTarget(Thickness);
    }

    private void DrawPen(PenLabels labels, MeleePositionalPen pen, string? tooltipKey = null,
        bool indentChildren = true)
    {
        pen.Enabled = DrawSwitch(labels.Toggle, pen.Enabled, tooltipKey);
        if (!pen.Enabled && !labels.ShowDetails)
            return;

        using var indent = indentChildren ? UiLayout.Indent() : default;
        if (TryEditColor(labels.Color, pen.Tint(), out var color))
            pen.Color = color;
        pen.Opacity = DrawOpacity(labels.Opacity, pen.Opacity);
        pen.Thickness = DrawThickness(labels.Thickness, pen.Thickness);
    }

    private bool DrawSwitch(string key, bool value, string? tooltipKey = null)
    {
        if (ConfigCheckbox.Draw(SettingSearch.Label(key), ref value))
            _positionalSavePending = true;
        if (tooltipKey is not null)
            UiTooltip.ForLast(App.Loc(tooltipKey));

        return value;
    }

    private float DrawOpacity(string key, float value)
    {
        var percent = value * 100f;
        if (!UiInput.SliderFloat(SettingSearch.Label(key), ref percent, 0f, 100f, "%.0f%%"))
            return value;
        _positionalSavePending = true;
        return percent / 100f;
    }

    private float DrawThickness(string key, float value)
    {
        if (UiInput.SliderFloat(SettingSearch.Label(key), ref value, 1f, 6f, "%.1f"))
            _positionalSavePending = true;

        return value;
    }

    private bool TryEditColor(string key, Vector4 tint, out double[] color)
    {
        var rgb = new Vector3(tint.X, tint.Y, tint.Z);
        if (UiInput.Color(SettingSearch.Label(key), ref rgb))
        {
            color = [rgb.X, rgb.Y, rgb.Z];
            _positionalSavePending = true;
            return true;
        }

        color = [];
        return false;
    }

    private void DrawPositionalModeOptions()
    {
        var style = PositionalStyle;
        for (var i = (int)MeleePositionalMode.Arc; i <= (int)MeleePositionalMode.Static; i++)
        {
            var mode = (MeleePositionalMode)i;
            if (UiSelect.Selectable(ModeLabel(mode), style.Mode == mode) && style.Mode != mode)
            {
                style.Mode = mode;
                _positionalSavePending = true;
            }
        }
    }

    private void SavePendingPositional()
    {
        if (!_positionalSavePending)
            return;

        _positionalSavePending = false;
        _configuration.Save(_pluginInterface);
    }

    private static string ModeLabel(MeleePositionalMode mode) => mode switch
    {
        MeleePositionalMode.Arc => App.Loc(PositionalKey + "style_arc"), // 环形进度
        MeleePositionalMode.Static => App.Loc(PositionalKey + "style_static"), // 无进度
        _ => App.Loc(PositionalKey + "style_sector"), // 扇形填充
    };
}
