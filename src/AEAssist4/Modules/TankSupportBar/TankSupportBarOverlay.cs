using System;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.TankSupportBar;

// 四坦统一的支援减热键栏：宿主级独立浮层，只负责绘制、命中与配置读写。
[Service(typeof(IUiOverlayRenderer))]
public sealed class TankSupportBarOverlay : IUiOverlayRenderer, IDisposable
{
    private const string WindowName = "###ae-tank-support-bar";
    private const float PanelPadding = 8f;
    private const float PanelRadius = 14f;
    private const float HeaderIconLogical = 28f;
    private const float SlotNumberWidth = 24f;
    private const float SlotGlyphGap = 4f;
    private const float SlotVerticalGap = 8f;
    private const float ExtraBottom = 4f;
    private static readonly string[] SlotKeys = CreateSlotKeys();
    private static readonly string[] SlotNumbers = CreateSlotNumbers();
    private static readonly string[] CooldownSecondsText = CreateCooldownSecondsText();

    private readonly Configuration _configuration;
    private readonly TankSupportBarService _bar;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiAura _aura;
    private readonly IMemApiDuty _duty;
    private readonly HudEditModeService _hudEditMode;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly HotkeyIconSkin _skin;
    private readonly Action _contextMenuAction;

    private bool _geometryInitialized;
    private Vector2 _dragStart;
    private float? _lastX;
    private float? _lastY;

    public TankSupportBarOverlay(
        Configuration configuration,
        TankSupportBarService bar,
        IMemApiIcon icons,
        IDalamudPluginInterface pluginInterface,
        IMemApiAura aura,
        IMemApiDuty duty,
        HudEditModeService hudEditMode)
    {
        _configuration = configuration;
        _bar = bar;
        _icons = icons;
        _aura = aura;
        _duty = duty;
        _hudEditMode = hudEditMode;
        _pluginInterface = pluginInterface;
        _skin = new HotkeyIconSkin(icons);
        _contextMenuAction = DrawContextMenuCore;
        _hudEditMode.ResetAllRequested += ResetPosition;
    }

    public void Dispose() => _hudEditMode.ResetAllRequested -= ResetPosition;

    private void ResetPosition()
    {
        _geometryInitialized = false;
        var settings = _configuration.TankSupportBar;
        if (settings.X is null && settings.Y is null)
            return;

        settings.X = null;
        settings.Y = null;
        _configuration.Save(_pluginInterface);
    }

    public void Draw()
    {
        var settings = _configuration.TankSupportBar;
        if (!_bar.IsBarActive || _bar.CurrentSelection is not { } selection)
        {
            _geometryInitialized = false;
            return;
        }

        if (!_configuration.OverlayVisibility.TankSupportBar.Allows(
                _aura.IsInCombat(), _duty.IsInDutyCondition(), _hudEditMode.IsActive,
                _configuration.OverlayVisibility.HideDuringQuestEvent && _aura.IsInQuestEventOrCutscene()))
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var iconSize = float.IsFinite(settings.IconSize)
            ? Math.Clamp(settings.IconSize, TankSupportBarSettings.MinIconSize, TankSupportBarSettings.MaxIconSize)
            : TankSupportBarSettings.DefaultIconSize;
        var cell = HotkeyIconSkin.CellSize(iconSize);
        var headerCell = HotkeyIconSkin.CellSize(HeaderIconLogical);
        var slotColumn = SlotNumberWidth * scale;
        var rowWidth = slotColumn + SlotGlyphGap * scale + cell.X;
        var headerWidth = selection.SupportsCover ? headerCell.X * 2f + 4f * scale : headerCell.X;
        var contentWidth = MathF.Max(cell.X, MathF.Max(rowWidth, headerWidth));

        var panel = new IslandPanelStyle(
            float.IsFinite(settings.BackgroundAlpha) ? Math.Clamp(settings.BackgroundAlpha, 0f, 1f) : TankSupportBarSettings.DefaultBackgroundAlpha,
            Radius: PanelRadius,
            PaddingX: PanelPadding,
            PaddingY: PanelPadding,
            ExtraBottom: ExtraBottom);

        if (!_geometryInitialized || _lastX != settings.X || _lastY != settings.Y)
        {
            ImGui.SetNextWindowPos(ResolvePosition(settings, scale), ImGuiCond.Always);
            _geometryInitialized = true;
            _lastX = settings.X;
            _lastY = settings.Y;
        }

        var editing = !settings.Locked || _hudEditMode.IsActive;
        var flags = IslandPanel.WindowFlags | ImGuiWindowFlags.NoFocusOnAppearing;
        if (!editing)
            flags |= ImGuiWindowFlags.NoMove;

        var accent = UiColors.Accent();
        using var theme = IslandTheme.Push(accent);
        using var panelStyle = IslandPanel.PushWindowStyle(panel);
        using var window = UiWindow.Begin(WindowName, flags);
        if (!window.Visible)
            return;

        var outline = UiAnim.Toggle(ImGui.GetID("##ts-outline"), editing, UiAnim.StateSeconds);
        using (IslandPanel.Begin(panel with { Outline = outline > 0f ? accent with { W = outline } : null }))
        {
            var contentOrigin = ImGui.GetCursorPos();
            var actionSnapshot = _bar.CaptureActionSnapshot(selection);
            var actionIcon = ResolveIcon(actionSnapshot.ActionId);
            DrawHeader(selection, contentWidth, headerCell, scale, actionSnapshot.Mode, actionIcon);
            ImGui.SetCursorPos(new Vector2(contentOrigin.X, contentOrigin.Y + headerCell.Y + 4f * scale));
            DrawDivider(contentWidth, scale);
            var rowsTop = contentOrigin.Y + headerCell.Y + 4f * scale + MathF.Max(1f, scale) + 4f * scale;
            var rowStep = cell.Y + SlotVerticalGap * scale;
            for (byte slot = TankSupportBarSettings.FirstSlot;
                 slot < TankSupportBarSettings.FirstSlot + TankSupportBarSettings.SlotCount;
                 slot++)
            {
                var row = slot - TankSupportBarSettings.FirstSlot;
                ImGui.SetCursorPos(new Vector2(contentOrigin.X, rowsTop + row * rowStep));
                DrawSlot(slot, cell, slotColumn, scale, settings, iconSize, in actionSnapshot, actionIcon);
            }
        }

        if (editing)
        {
            var before = ImGui.GetWindowPos();
            var active = IslandPanel.DragSurfaceAt("##ts-drag", IslandPanel.LastBackingMin,
                IslandPanel.LastBackingMax - IslandPanel.LastBackingMin, out var released);
            if (active && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                _dragStart = before;
                // Ignore pointer motion that preceded the press.
                if (ImGui.GetWindowPos() != before)
                    ImGui.SetWindowPos(before);
            }
            if (released && before != _dragStart)
            {
                if (_hudEditMode.IsActive)
                {
                    var snapped = _hudEditMode.Snap(before, scale);
                    ImGui.SetWindowPos(UiWindow.ClampPositionToViewport(snapped, ImGui.GetWindowSize()));
                }
                var position = ImGui.GetWindowPos();
                settings.X = position.X;
                settings.Y = position.Y;
                _lastX = settings.X;
                _lastY = settings.Y;
                _configuration.Save(_pluginInterface);
            }
        }

        DrawContextMenu();
    }

    private static Vector2 ResolvePosition(TankSupportBarSettings settings, float scale)
    {
        var viewport = ImGui.GetMainViewport();
        var fallback = new Vector2(viewport.WorkPos.X + 300f * scale, viewport.WorkPos.Y + 140f * scale);
        return new Vector2(
            settings.X is { } x && float.IsFinite(x) ? x : fallback.X,
            settings.Y is { } y && float.IsFinite(y) ? y : fallback.Y);
    }

    private void DrawHeader(TankSupportActionSelection selection, float contentWidth, Vector2 headerCell, float scale,
        TankSupportMode activeMode, ImTextureID? activeIcon)
    {
        var startX = ImGui.GetCursorPosX();
        if (selection.SupportsCover)
        {
            var total = headerCell.X * 2f + 4f * scale;
            ImGui.SetCursorPosX(startX + MathF.Max(0f, (contentWidth - total) * 0.5f));
            DrawModeButton(TankSupportMode.Primary, headerCell, activeMode == TankSupportMode.Primary ? activeIcon : null);
            ImGui.SameLine(0f, 4f * scale);
            DrawModeButton(TankSupportMode.Cover, headerCell, activeMode == TankSupportMode.Cover ? activeIcon : null);
        }
        else
        {
            ImGui.SetCursorPosX(startX + MathF.Max(0f, (contentWidth - headerCell.X) * 0.5f));
            DrawPrimaryHeaderIcon(headerCell, activeIcon);
        }

    }

    private void DrawModeButton(TankSupportMode mode, Vector2 cell, ImTextureID? cachedIcon)
    {
        var active = _bar.Mode == mode;
        var icon = cachedIcon ?? ResolveIcon(_bar.ResolveActionId(mode));
        var result = _skin.Draw(
            mode == TankSupportMode.Cover ? "##ts-mode-cover" : "##ts-mode-primary",
            cell,
            icon,
            null,
            string.Empty,
            enabled: true,
            active: active,
            troubled: active && mode == TankSupportMode.Cover,
            unavailable: false,
            clickBlocked: false,
            allowFrameOverflow: true);
        if (result.Pressed)
            _bar.SetMode(mode);

        if (!ImGui.IsItemHovered())
            return;

        var name = _bar.ResolveActionName(mode);
        if (string.IsNullOrEmpty(name))
            name = App.Loc("tank_support.title"); // 支援减
        var hintKey = mode == TankSupportMode.Cover
            ? "tank_support.tooltip_cover_hint" // 保护施放成功后自动切回干预
            : "tank_support.tooltip_mode_hint"; // 点击切换支援技能。
        UiTooltip.ForLast($"{name}\n{App.Loc(hintKey)}");
    }

    private void DrawPrimaryHeaderIcon(Vector2 cell, ImTextureID? icon)
    {
        _skin.Draw("##ts-header-action", cell, icon, null, string.Empty,
            enabled: true, active: false, troubled: false, unavailable: false, clickBlocked: true, allowFrameOverflow: true);
        if (!ImGui.IsItemHovered())
            return;

        var name = _bar.ResolveActionName(TankSupportMode.Primary);
        if (!string.IsNullOrEmpty(name))
            UiTooltip.ForLast(name);
    }

    private static void DrawDivider(float contentWidth, float scale)
    {
        UiLayout.Placeholder(new Vector2(contentWidth, MathF.Max(1f, scale)));
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        ImGui.GetWindowDrawList().AddRectFilled(min, max, ImGui.GetColorU32(UiColors.IslandLine));
    }

    private void DrawSlot(byte slot, Vector2 cell, float slotColumn, float scale, TankSupportBarSettings settings,
        float iconSize, in TankSupportActionSnapshot actionSnapshot, ImTextureID? icon)
    {
        var index = slot - TankSupportBarSettings.FirstSlot;
        var state = _bar.GetSlotState(slot, in actionSnapshot);
        var chord = settings.GetChord(index);
        var key = SlotKeys[index];
        var skillReady = state.TargetReady;
        var coolingBlocked = RotationOverlayRenderer.IsClickBlockedByCooldown(state.CooldownMs);
        var canClick = state.CanActivate && !coolingBlocked;
        var unavailable = state.CoolingDown || !skillReady;
        var active = _bar.IsSlotActive(slot);
        var badge = chord.KeyCode > 0 ? HotkeyFormatter.FormatCompact(chord) : string.Empty;

        // 槽位号占用独立左列，与键位角标、冷却数字和充能角标都不重叠。
        UiLayout.Placeholder(new Vector2(slotColumn, cell.Y));
        var numberMin = ImGui.GetItemRectMin();
        var number = SlotNumbers[index];
        // 槽位号用正文字号并始终全亮，配深色描边，方便一眼对应小队 2–8 号位。
        var fontSize = ImGui.GetFontSize();
        var textSize = UiFont.Measure(number, fontSize);
        var numberPos = new Vector2(
            numberMin.X + MathF.Max(0f, (slotColumn - textSize.X) * 0.5f),
            numberMin.Y + MathF.Max(0f, (cell.Y - textSize.Y) * 0.5f));
        var numberDrawList = ImGui.GetWindowDrawList();
        UiFont.Draw(numberDrawList, UiFont.Snap(numberPos + new Vector2(scale, scale)),
            ImGui.GetColorU32(0xCC000000u), number, fontSize);
        UiFont.Draw(numberDrawList, UiFont.Snap(numberPos),
            ImGui.GetColorU32(UiColors.IslandText), number, fontSize);

        ImGui.SameLine(0f, SlotGlyphGap * scale);
        var result = _skin.Draw(key, cell, icon, null, badge,
            enabled: skillReady,
            active: active,
            troubled: state.Mode == TankSupportMode.Cover,
            unavailable: unavailable,
            clickBlocked: !canClick,
            allowFrameOverflow: true);

        if (result.Pressed)
            _bar.TryActivate(slot);

        if (icon.HasValue)
            DrawCooldownAndCharges(result, state, scale, iconSize);

        if (ImGui.IsItemHovered())
            ShowSlotTooltip(state, chord, _bar.ResolveActionName(state.Mode), slot);

    }

    private void DrawCooldownAndCharges(HotkeyIconSkin.TileDrawResult result, in TankSupportSlotState state,
        float scale, float iconSize)
    {
        var drawList = ImGui.GetWindowDrawList();
        if (RotationOverlayRenderer.IsCoolingDown(state.DisplayCooldownMs) && state.DisplayCooldownMs < 3_600_000f)
        {
            var secondsValue = (int)MathF.Ceiling(state.DisplayCooldownMs / 1000f);
            var seconds = secondsValue >= 0 && secondsValue < CooldownSecondsText.Length
                ? CooldownSecondsText[secondsValue]
                : secondsValue.ToString(CultureInfo.InvariantCulture);
            var side = MathF.Min(result.IconMax.X - result.IconMin.X, result.IconMax.Y - result.IconMin.Y);
            var fontSize = MathF.Max(14f * scale, MathF.Round(side * 0.5f));
            var font = ImGui.GetFont();
            var textSize = ImGui.CalcTextSize(seconds) * (fontSize / MathF.Max(1f, ImGui.GetFontSize()));
            var center = (result.IconMin + result.IconMax) * 0.5f;
            var position = UiFont.Snap(center - textSize * 0.5f);
            var outline = MathF.Max(1f, MathF.Round(scale));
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

            var fillPasses = ImGui.GetStyle().Alpha >= 0.99f ? 3 : 1;
            for (var pass = 0; pass < fillPasses; pass++)
                drawList.AddText(font, fontSize, position, fillColor, seconds);
        }

        if (state.MaxCharges <= 1)
            return;

        var charges = Math.Clamp((int)state.Charges, 0, 3);
        var pip = HotkeyIconSkin.TileSideFor(iconSize) * 0.3f;
        // 右下角是键位角标，充能层数放右上角。
        _skin.DrawCharge(drawList, charges,
            new Vector2(result.IconMax.X - pip - 2f * scale, result.IconMin.Y + 2f * scale), pip);
    }

    private static void ShowSlotTooltip(in TankSupportSlotState state, HotkeyChord chord, string actionName, byte slot)
    {
        var title = string.IsNullOrEmpty(actionName) ? App.Loc("tank_support.title") : actionName; // 支援减
        var text = App.Loc("tank_support.tooltip_slot_title", title, slot); // {0} · {1} 号位
        text += "\n" + (chord.KeyCode > 0
            ? App.Loc("tank_support.tooltip_binding", HotkeyFormatter.Describe(chord)) // 热键：{0}
            : App.Loc("tank_support.tooltip_unbound")); // 热键：未绑定
        text += "\n" + App.Loc(ReasonKey(state.Reason));
        if (RotationOverlayRenderer.IsCoolingDown(state.DisplayCooldownMs) && state.DisplayCooldownMs < 3_600_000f)
            text += "\n" + App.Loc("tank_support.tooltip_cooldown", (int)MathF.Ceiling(state.DisplayCooldownMs / 1000f)); // 冷却中，剩余 {0} 秒
        if (state.MaxCharges > 1)
            text += "\n" + App.Loc("tank_support.tooltip_charges", state.Charges, state.MaxCharges); // 充能 {0}/{1}
        if (state.Mode == TankSupportMode.Cover)
            text += "\n" + App.Loc("tank_support.tooltip_cover_hint"); // 保护施放成功后自动切回干预
        UiTooltip.ForLast(text);
    }

    private static string ReasonKey(TankSupportUnavailableReason reason) => reason switch
    {
        TankSupportUnavailableReason.EmptySlot => "tank_support.tooltip_state_empty", // 该槽位没有小队成员
        TankSupportUnavailableReason.Dead => "tank_support.tooltip_state_dead", // 成员已死亡
        TankSupportUnavailableReason.Untargetable => "tank_support.tooltip_state_untargetable", // 成员当前不可选中
        TankSupportUnavailableReason.PlayerDead => "tank_support.tooltip_state_player_dead", // 你已死亡
        TankSupportUnavailableReason.OutOfRange => "tank_support.tooltip_state_range", // 超出技能射程
        TankSupportUnavailableReason.NotUnlocked => "tank_support.tooltip_state_unlocked", // 技能尚未解锁
        TankSupportUnavailableReason.LevelTooLow => "tank_support.tooltip_state_level", // 等级不足
        TankSupportUnavailableReason.NotEnoughResource => "tank_support.tooltip_state_resource", // 资源不足
        TankSupportUnavailableReason.NoSession => "tank_support.tooltip_state_no_session", // 没有可用的战斗循环
        TankSupportUnavailableReason.HostNotRunning => "tank_support.tooltip_state_host", // 战斗循环未运行
        TankSupportUnavailableReason.None => "tank_support.tooltip_state_ready", // 可以使用
        _ => "tank_support.tooltip_state_ready", // 可以使用
    };

    private void DrawContextMenu() => UiPopup.ContextWindow("ts-context", _contextMenuAction);

    private void DrawContextMenuCore()
    {
        var settings = _configuration.TankSupportBar;
        var lockLabel = settings.Locked
            ? App.Loc("tank_support.context_unlock") // 解锁位置
            : App.Loc("tank_support.context_lock"); // 锁定位置
        if (UiSelect.Selectable(lockLabel, false))
        {
            settings.Locked = !settings.Locked;
            _configuration.Save(_pluginInterface);
        }

        if (UiSelect.Selectable(App.Loc("tank_support.context_reset"), false)) // 恢复默认位置
            ResetPosition();

        if (UiSelect.Selectable(App.Loc("tank_support.context_hide"), false)) // 隐藏支援减热键栏
        {
            settings.Enabled = false;
            _configuration.Save(_pluginInterface);
        }
    }

    private static string[] CreateSlotKeys()
    {
        var values = new string[TankSupportBarSettings.SlotCount];
        for (var i = 0; i < values.Length; i++)
            values[i] = $"##ts-slot-{TankSupportBarSettings.FirstSlot + i}";
        return values;
    }

    private static string[] CreateSlotNumbers()
    {
        var values = new string[TankSupportBarSettings.SlotCount];
        for (var i = 0; i < values.Length; i++)
            values[i] = (TankSupportBarSettings.FirstSlot + i).ToString(CultureInfo.InvariantCulture);
        return values;
    }

    private static string[] CreateCooldownSecondsText()
    {
        var values = new string[121];
        for (var i = 0; i < values.Length; i++)
            values[i] = i.ToString(CultureInfo.InvariantCulture);
        return values;
    }

    private ImTextureID? ResolveIcon(uint actionId)
    {
        if (actionId == 0)
            return null;
        return _icons.GetActionTexture(actionId, out var texture) && texture is not null
            ? texture.Handle
            : null;
    }
}
