using AEAssist4.Framework.Windows;

namespace AEAssist4.Config;

// 所有 ACR 共用的全局浮层外观配置：实时生效并由宿主统一持久化。
// 数值区间沿用 OverlayLayoutLimits，避免同一套区间在配置和布局两处各写一份。UI 在 InterfaceModule 与总览外观页编辑。
[Serializable]
public sealed class OverlayStyleDefaults
{
    private const double Epsilon = 1e-6;
    // 反序列化可能得到越界或非有限数（手动改配置、旧版本残留），读进来先归一化。
    public double[] AccentColor { get; set; } = OverlayLayoutLimits.DefaultAccentColor();
    public float IconSize { get; set; } = OverlayLayoutLimits.DefaultIconSize;
    public float PillHeight { get; set; } = OverlayLayoutLimits.DefaultPillHeight;
    public float ItemSpacing { get; set; } = OverlayLayoutLimits.DefaultItemSpacing;
    public double PaneAlpha { get; set; } = OverlayLayoutLimits.DefaultPaneAlpha;

    // 三个行为开关的默认值：与浮层外观页同名（锁定时隐藏标题栏、显示浮层标题、鼠标穿透）。
    public bool HideTitleWhenLocked { get; set; } = OverlayLayoutLimits.DefaultHideTitleWhenLocked;
    public bool PaneTitles { get; set; } = OverlayLayoutLimits.DefaultPaneTitles;
    public bool Clickthrough { get; set; }

    /// <summary>把所有字段钳回合法区间；返回自身便于链式使用。bool 字段无需归一化。</summary>
    public OverlayStyleDefaults Normalize()
    {
        AccentColor = NormalizeAccent(AccentColor);
        IconSize = Clamp(IconSize, OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize, OverlayLayoutLimits.DefaultIconSize);
        PillHeight = Clamp(PillHeight, OverlayLayoutLimits.MinPillHeight, OverlayLayoutLimits.MaxPillHeight, OverlayLayoutLimits.DefaultPillHeight);
        ItemSpacing = Clamp(ItemSpacing, OverlayLayoutLimits.MinItemSpacing, OverlayLayoutLimits.MaxItemSpacing, OverlayLayoutLimits.DefaultItemSpacing);
        PaneAlpha = Clamp(PaneAlpha, OverlayLayoutLimits.MinAlpha, OverlayLayoutLimits.MaxAlpha, OverlayLayoutLimits.DefaultPaneAlpha);
        return this;
    }

    /// <summary>主色的合法化副本：非 3 分量或越界时回退到内置默认色。</summary>
    public static double[] NormalizeAccent(double[]? accent)
        => accent is { Length: 3 }
           && accent[0] is >= 0d and <= 1d
           && accent[1] is >= 0d and <= 1d
           && accent[2] is >= 0d and <= 1d
            ? [accent[0], accent[1], accent[2]]
            : OverlayLayoutLimits.DefaultAccentColor();

    /// <summary>判断当前外观配置是否仍等于内置默认值（用于首次从旧 ACR 存档迁移时决定是否带入旧外观）。</summary>
    public bool IsBuiltInDefault()
    {
        var defAccent = OverlayLayoutLimits.DefaultAccentColor();
        return AccentEquals(AccentColor, defAccent)
            && Math.Abs(IconSize - OverlayLayoutLimits.DefaultIconSize) <= Epsilon
            && Math.Abs(PillHeight - OverlayLayoutLimits.DefaultPillHeight) <= Epsilon
            && Math.Abs(ItemSpacing - OverlayLayoutLimits.DefaultItemSpacing) <= Epsilon
            && Math.Abs(PaneAlpha - OverlayLayoutLimits.DefaultPaneAlpha) <= Epsilon
            && HideTitleWhenLocked == OverlayLayoutLimits.DefaultHideTitleWhenLocked
            && PaneTitles == OverlayLayoutLimits.DefaultPaneTitles
            && !Clickthrough;
    }

    /// <summary>值语义比较两份外观配置是否一致。</summary>
    public bool ValueEquals(OverlayStyleDefaults? other)
    {
        if (other is null)
            return false;
        return AccentEquals(AccentColor, other.AccentColor)
            && Math.Abs(IconSize - other.IconSize) <= Epsilon
            && Math.Abs(PillHeight - other.PillHeight) <= Epsilon
            && Math.Abs(ItemSpacing - other.ItemSpacing) <= Epsilon
            && Math.Abs(PaneAlpha - other.PaneAlpha) <= Epsilon
            && HideTitleWhenLocked == other.HideTitleWhenLocked
            && PaneTitles == other.PaneTitles
            && Clickthrough == other.Clickthrough;
    }

    /// <summary>从源配置原地复制全部字段。</summary>
    public void CopyFrom(OverlayStyleDefaults source)
    {
        ArgumentNullException.ThrowIfNull(source);
        AccentColor = NormalizeAccent(source.AccentColor);
        IconSize = source.IconSize;
        PillHeight = source.PillHeight;
        ItemSpacing = source.ItemSpacing;
        PaneAlpha = source.PaneAlpha;
        HideTitleWhenLocked = source.HideTitleWhenLocked;
        PaneTitles = source.PaneTitles;
        Clickthrough = source.Clickthrough;
    }

    /// <summary>将全部外观字段原地恢复为内置默认值。</summary>
    public void ResetToBuiltInDefaults()
    {
        AccentColor = OverlayLayoutLimits.DefaultAccentColor();
        IconSize = OverlayLayoutLimits.DefaultIconSize;
        PillHeight = OverlayLayoutLimits.DefaultPillHeight;
        ItemSpacing = OverlayLayoutLimits.DefaultItemSpacing;
        PaneAlpha = OverlayLayoutLimits.DefaultPaneAlpha;
        HideTitleWhenLocked = OverlayLayoutLimits.DefaultHideTitleWhenLocked;
        PaneTitles = OverlayLayoutLimits.DefaultPaneTitles;
        Clickthrough = false;
    }

    private static bool AccentEquals(double[]? a, double[]? b)
    {
        var left = NormalizeAccent(a);
        var right = NormalizeAccent(b);
        return Math.Abs(left[0] - right[0]) <= Epsilon
            && Math.Abs(left[1] - right[1]) <= Epsilon
            && Math.Abs(left[2] - right[2]) <= Epsilon;
    }

    private static float Clamp(float value, float min, float max, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static double Clamp(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
