using System.Numerics;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.Config;

// 边框、距离圈与判定点独立保存开关和画笔，关闭后仍保留颜色与线宽。
[Serializable]
public sealed class MeleePositionalPen
{
    private readonly Vector4 _fallback;
    private double[] _color;

    public MeleePositionalPen() : this(UiColors.TextPrimary) { }

    internal MeleePositionalPen(Vector4 color)
    {
        _fallback = color;
        _color = MeleePositionalStyle.Rgb(color);
    }

    public bool Enabled { get; set; }
    public float Thickness { get; set => field = ClampThickness(value); } = 2f;
    public float Opacity { get; set => field = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f; } = 1f;

    public double[] Color
    {
        get => (double[])_color.Clone();
        set => _color = MeleePositionalStyle.NormalizeRgb(value, _fallback);
    }

    internal Vector4 Tint() => new((float)_color[0], (float)_color[1], (float)_color[2], Opacity);

    internal static float ClampThickness(float value) => float.IsFinite(value) ? Math.Clamp(value, 1f, 6f) : 2f;
}
