using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 独立编辑身位提示外观，主界面只保留总开关和设置入口。
[Service]
internal sealed class MeleePositionalSettingsWindow : Window
{
    private const string Key = "combat.melee_positional_";
    private const string WindowId = "###MeleePositionalSettings";
    private static readonly PenLabels BorderLabels = new(Key + "border");
    private static readonly PenLabels AttackLabels = new(Key + "attack_range");
    private static readonly PenLabels GibbonRangeLabels = new(Key + "gibbon_range");
    private static readonly PenLabels PointLabels = new(Key + "player_point");
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly Action _drawSettings;
    private readonly Action _drawModeOptions;
    private IslandTheme.Scope _theme;
    private bool _savePending;

    public MeleePositionalSettingsWindow(Configuration configuration, IDalamudPluginInterface pluginInterface)
        : base(App.Loc(Key + "appearance") + WindowId)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _drawSettings = DrawSettings;
        _drawModeOptions = DrawModeOptions;
        AllowPinning = false;
        AllowClickthrough = false;
        Size = new Vector2(480, 690);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(450, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    private MeleePositionalStyle Style => _configuration.CombatRoutine.MeleePositionalStyle;

    internal void Open()
    {
        IsOpen = true;
        BringToFront();
    }

    public override void PreDraw()
    {
        var title = App.Loc(Key + "appearance"); // 身位设置
        if (!WindowName.AsSpan(0, WindowName.Length - WindowId.Length).SequenceEqual(title))
            WindowName = title + WindowId;
        AllowBackgroundBlur = false;
        Flags |= ImGuiWindowFlags.NoCollapse;
        _theme = IslandTheme.Push(fadeId: 0xAE000034u);
    }

    public override void PostDraw() => _theme.Dispose();

    public override void OnClose() => SavePending();

    public override void Draw()
    {
        UiGlass.WindowBackdrop();
        UiLayout.Child("##positional-settings", Vector2.Zero, _drawSettings);
        // 调色盘内有独立活动项，等编辑结束后再写盘。
        if (!ImGui.IsAnyItemActive())
            SavePending();
    }

    private void DrawSettings()
    {
        var style = Style;
        using var width = UiLayout.WithItemWidth(184f);
        UiText.Label(App.Loc(Key + "section_hint")); // 身位提示
        UiSelect.Combo(App.Loc(Key + "style"), ModeLabel(style.Mode), _drawModeOptions); // 身位提示样式
        var size = style.SizeScale * 100f;
        if (UiInput.SliderFloat(App.Loc(Key + "size"), ref size, // 身位提示大小
                MeleePositionalStyle.MinSizeScale * 100f, MeleePositionalStyle.MaxSizeScale * 100f, "%.0f%%"))
        {
            style.SizeScale = size / 100f;
            _savePending = true;
        }

        style.LineThickness = DrawThickness(Key + "thickness", style.LineThickness); // 线条粗细
        if (TryEditColor(Key + "aligned_color", style.Tint(true), out var aligned)) // 已到位颜色
            style.AlignedColor = aligned;
        style.AlignedOpacity = DrawOpacity(Key + "aligned_opacity", style.AlignedOpacity); // 已到位不透明度
        if (TryEditColor(Key + "adjust_color", style.Tint(false), out var adjust)) // 需调整颜色
            style.AdjustColor = adjust;
        style.AdjustOpacity = DrawOpacity(Key + "adjust_opacity", style.AdjustOpacity); // 需调整不透明度
        DrawPen(BorderLabels, style.Border); // 独立边框

        UiLayout.Divider();
        UiText.Label(App.Loc(Key + "section_ranges")); // 辅助范围
        DrawPen(AttackLabels, style.AttackRange, Key + "attack_range_hint"); // 显示目标攻击范围
        if (style.AttackRange.Enabled)
        {
            using var gibbonIndent = UiLayout.Indent();
            DrawPen(GibbonRangeLabels, style.GibbonRange, Key + "gibbon_range_hint", indentChildren: false); // 显示长臂猿范围
            if (style.GibbonRange.Enabled)
            {
                var extraDistance = style.GibbonRangeExtraDistance;
                if (UiInput.SliderFloat(App.Loc(Key + "gibbon_range_extra_distance"), ref extraDistance, 0f,
                        MeleePositionalStyle.MaxGibbonRangeExtraDistance, "%.1f")) // 增加距离
                {
                    style.GibbonRangeExtraDistance = extraDistance;
                    _savePending = true;
                }
            }
        }

        style.RangeRingAtPlayerHeight = DrawSwitch(Key + "range_ring_self_height", style.RangeRingAtPlayerHeight,
            Key + "range_ring_self_height_hint"); // 以自身高度绘制范围圈

        UiLayout.Divider();
        UiText.Label(App.Loc(Key + "section_point")); // 玩家判定
        DrawPen(PointLabels, style.PlayerPoint); // 显示玩家判定点
        if (style.PlayerPoint.Enabled)
        {
            using var indent = UiLayout.Indent();
            style.PlayerPointCombatOnly = DrawSwitch(Key + "player_point_combat_only", style.PlayerPointCombatOnly); // 仅在战斗中显示
            style.PlayerPointAutoColor = DrawSwitch(Key + "player_point_auto_color", style.PlayerPointAutoColor,
                Key + "player_point_auto_color_hint"); // 自动改变颜色
        }

        UiLayout.Divider();
        if (ScaledButton.Draw(App.Loc(Key + "reset"))) // 恢复身位提示默认样式
        {
            _configuration.CombatRoutine.MeleePositionalStyle = new MeleePositionalStyle();
            _savePending = true;
        }
    }

    // 词条名只在初始化时组合，翻译仍按当前语言读取。
    private sealed class PenLabels(string key)
    {
        internal string Toggle { get; } = key;
        internal string Color { get; } = key + "_color";
        internal string Opacity { get; } = key + "_opacity";
        internal string Thickness { get; } = key + "_thickness";
    }

    /// <summary>绘制开关；启用后展开该画笔的颜色、不透明度与粗细。</summary>
    /// <param name="labels">词条键组。</param>
    /// <param name="pen">要编辑的画笔。</param>
    /// <param name="tooltipKey">开关悬停说明词条键，可为空。</param>
    /// <param name="indentChildren">启用后是否将颜色、不透明度与粗细缩进一级。</param>
    private void DrawPen(PenLabels labels, MeleePositionalPen pen, string? tooltipKey = null,
        bool indentChildren = true)
    {
        pen.Enabled = DrawSwitch(labels.Toggle, pen.Enabled, tooltipKey);
        if (!pen.Enabled)
            return;

        using var indent = indentChildren ? UiLayout.Indent() : default;
        if (TryEditColor(labels.Color, pen.Tint(), out var color))
            pen.Color = color;
        pen.Opacity = DrawOpacity(labels.Opacity, pen.Opacity);
        pen.Thickness = DrawThickness(labels.Thickness, pen.Thickness);
    }

    /// <summary>绘制开关并按需保存配置。</summary>
    /// <param name="key">开关文案词条键。</param>
    /// <param name="value">开关当前值。</param>
    /// <param name="tooltipKey">悬停说明词条键，可为空。</param>
    private bool DrawSwitch(string key, bool value, string? tooltipKey = null)
    {
        if (ConfigCheckbox.Draw(App.Loc(key), ref value))
            _savePending = true;
        if (tooltipKey is not null)
            UiTooltip.ForLast(App.Loc(tooltipKey));

        return value;
    }

    private float DrawOpacity(string key, float value)
    {
        var percent = value * 100f;
        if (!UiInput.SliderFloat(App.Loc(key), ref percent, 0f, 100f, "%.0f%%"))
            return value;
        _savePending = true;
        return percent / 100f;
    }

    private float DrawThickness(string key, float value)
    {
        if (UiInput.SliderFloat(App.Loc(key), ref value, 1f, 6f, "%.1f"))
            _savePending = true;

        return value;
    }

    private bool TryEditColor(string key, Vector4 tint, out double[] color)
    {
        var rgb = new Vector3(tint.X, tint.Y, tint.Z);
        if (UiInput.Color(App.Loc(key), ref rgb))
        {
            color = [rgb.X, rgb.Y, rgb.Z];
            _savePending = true;
            return true;
        }

        color = [];
        return false;
    }

    private void DrawModeOptions()
    {
        var style = Style;
        for (var i = (int)MeleePositionalMode.Arc; i <= (int)MeleePositionalMode.Static; i++)
        {
            var mode = (MeleePositionalMode)i;
            if (UiSelect.Selectable(ModeLabel(mode), style.Mode == mode) && style.Mode != mode)
            {
                style.Mode = mode;
                _savePending = true;
            }
        }
    }

    private void SavePending()
    {
        if (!_savePending)
            return;

        _savePending = false;
        _configuration.Save(_pluginInterface);
    }

    private static string ModeLabel(MeleePositionalMode mode) => mode switch
    {
        MeleePositionalMode.Arc => App.Loc(Key + "style_arc"), // 环形进度
        MeleePositionalMode.Static => App.Loc(Key + "style_static"), // 无进度
        _ => App.Loc(Key + "style_sector"), // 扇形填充
    };
}
