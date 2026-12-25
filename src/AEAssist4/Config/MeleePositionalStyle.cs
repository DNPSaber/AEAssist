using System.Numerics;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.Config;

// 环形进度保留原版表现，扇形和无进度分别使用径向填充和静态弧带。
public enum MeleePositionalMode
{
    Arc = 0,
    Sector = 1,
    Static = 2,
}

// 身位提示器的独立外观。载入和交互共用属性约束，绘制时只读取。
[Serializable]
public sealed class MeleePositionalStyle
{
    internal const float MinSizeScale = 0.5f;
    internal const float MaxSizeScale = 2f;
    internal const float DefaultFillOpacity = 0.24f;
    private const float DefaultGibbonRangeExtraDistance = 2f;
    internal const float MaxGibbonRangeExtraDistance = 5f;
    private const MeleePositionalMode DefaultMode = MeleePositionalMode.Sector;
    private MeleePositionalMode _mode = DefaultMode;
    private float _sizeScale = 1f;
    private float _gibbonRangeExtraDistance = DefaultGibbonRangeExtraDistance;
    private float? _alignedOpacity;
    private float? _adjustOpacity;
    private double[] _alignedColor = Rgb(UiColors.StateRunning);
    private double[] _adjustColor = Rgb(UiColors.StatePaused);

    public MeleePositionalMode Mode
    {
        get => _mode;
        set => _mode = value is MeleePositionalMode.Arc or MeleePositionalMode.Sector or MeleePositionalMode.Static
            ? value : DefaultMode;
    }

    public float SizeScale
    {
        get => _sizeScale;
        set => _sizeScale = float.IsFinite(value) ? Math.Clamp(value, MinSizeScale, MaxSizeScale) : 1f;
    }

    // 只读入旧版共用透明度，优先保留已设置的分项值，与 JSON 字段顺序无关。
    public float FillOpacity
    {
        set
        {
            _alignedOpacity ??= ClampOpacity(value);
            _adjustOpacity ??= ClampOpacity(value);
        }
    }

    public float AlignedOpacity
    {
        get => _alignedOpacity ?? DefaultFillOpacity;
        set => _alignedOpacity = ClampOpacity(value);
    }

    public float AdjustOpacity
    {
        get => _adjustOpacity ?? DefaultFillOpacity;
        set => _adjustOpacity = ClampOpacity(value);
    }

    public float LineThickness { get; set => field = MeleePositionalPen.ClampThickness(value); } = 2f;
    internal bool HasRangeRing => AttackRange.Enabled;
    // 长臂猿范围依附于目标攻击范围圈，未启用内圈时不绘制也不参与判定点变色。
    internal bool HasGibbonRange => AttackRange.Enabled && GibbonRange.Enabled;

    public bool PlayerPointCombatOnly { get; set; }
    /// <summary>进入范围圈时判定点颜色改为对应范围圈颜色（默认开启）。</summary>
    public bool PlayerPointAutoColor { get; set; } = true;
    /// <summary>范围圈以玩家自身高度绘制（默认开启；关闭时跟随目标高度）。</summary>
    public bool RangeRingAtPlayerHeight { get; set; } = true;
    /// <summary>使用远程职业（远程物理、法系、治疗）时不绘制辅助范围圈（默认开启）。</summary>
    public bool HideRangeRingsForRanged { get; set; } = true;
    public MeleePositionalPen Border { get; set => field = value ?? new(UiColors.TextPrimary); } = new(UiColors.TextPrimary);
    public MeleePositionalPen AttackRange { get; set => field = value ?? new(UiColors.PositionalAttackRange); } = new(UiColors.PositionalAttackRange);
    public MeleePositionalPen GibbonRange { get; set => field = value ?? new(UiColors.Info); } = new(UiColors.Info);
    public MeleePositionalPen PlayerPoint { get; set => field = value ?? new(UiColors.Warning); } = new(UiColors.Warning);

    /// <summary>长臂猿范围在目标攻击范围圈基础上额外增加的距离（0–5 米，默认 2）。</summary>
    public float GibbonRangeExtraDistance
    {
        get => _gibbonRangeExtraDistance;
        set => _gibbonRangeExtraDistance = float.IsFinite(value)
            ? Math.Clamp(value, 0f, MaxGibbonRangeExtraDistance) : DefaultGibbonRangeExtraDistance;
    }

    public double[] AlignedColor
    {
        get => (double[])_alignedColor.Clone();
        set => _alignedColor = NormalizeRgb(value, UiColors.StateRunning);
    }

    public double[] AdjustColor
    {
        get => (double[])_adjustColor.Clone();
        set => _adjustColor = NormalizeRgb(value, UiColors.StatePaused);
    }

    internal Vector4 Tint(bool aligned)
    {
        var rgb = aligned ? _alignedColor : _adjustColor;
        return new Vector4((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f);
    }

    internal float Opacity(bool aligned) => aligned ? AlignedOpacity : AdjustOpacity;

    private static float ClampOpacity(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : DefaultFillOpacity;

    internal static double[] NormalizeRgb(double[]? rgb, Vector4 fallback)
    {
        if (rgb is not { Length: 3 }
            || !double.IsFinite(rgb[0]) || !double.IsFinite(rgb[1]) || !double.IsFinite(rgb[2]))
            return Rgb(fallback);

        return [Math.Clamp(rgb[0], 0d, 1d), Math.Clamp(rgb[1], 0d, 1d), Math.Clamp(rgb[2], 0d, 1d)];
    }

    internal static double[] Rgb(Vector4 color) => [color.X, color.Y, color.Z];
}
