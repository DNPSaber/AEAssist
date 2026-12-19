using AEAssist4.Framework.Windows;

namespace AEAssist4.Config;

// 宿主级默认外观样式：新建浮层布局、浮层「恢复默认样式」与「刷新全部 ACR 外观配置」都从这里取值。
// 只作为"新值从哪来"的来源；普通已有存档不会被它覆盖，只有用户显式点强制按钮才会批量回填。
// 数值区间沿用 OverlayLayoutLimits，避免同一套区间在配置和布局两处各写一份。UI 在 InterfaceModule 里编辑。
[Serializable]
public sealed class OverlayStyleDefaults
{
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

    private static float Clamp(float value, float min, float max, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static double Clamp(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
