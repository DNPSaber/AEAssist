using AEAssist4.Framework.Windows;

namespace AEAssist4.Config;

/// <summary>单个全局共享浮窗（AI 控制或 AI 热键）的布局与显隐设置。</summary>
[Serializable]
public sealed record SharedOverlayPaneSettings
{
    public bool Visible { get; init; } = true;
    public float? X { get; init; }
    public float? Y { get; init; }
    public int PerRow { get; init; } = OverlayLayoutLimits.DefaultControlsPerRow;
    public double Alpha { get; init; } = OverlayLayoutLimits.DefaultPaneAlpha;
    public bool Locked { get; init; } = true;

    internal static double NormalizeAlpha(double alpha)
        => double.IsFinite(alpha)
            ? Math.Clamp(alpha, OverlayLayoutLimits.MinAlpha, OverlayLayoutLimits.MaxAlpha)
            : OverlayLayoutLimits.DefaultPaneAlpha;

    internal SharedOverlayPaneSettings Normalize(int defaultPerRow)
    {
        var posValid = (X is null && Y is null) || (X is { } x && Y is { } y && float.IsFinite(x) && float.IsFinite(y));
        var perRow = PerRow > 0
            ? Math.Clamp(PerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow)
            : Math.Clamp(defaultPerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow);
        var alpha = NormalizeAlpha(Alpha);
        if (posValid && perRow == PerRow && alpha.Equals(Alpha))
            return this;

        return this with
        {
            X = posValid ? X : null,
            Y = posValid ? Y : null,
            PerRow = perRow,
            Alpha = alpha,
        };
    }

    internal static SharedOverlayPaneSettings FromPaneLayout(OverlayPaneLayout pane)
    {
        var posValid = float.IsFinite(pane.X) && float.IsFinite(pane.Y);
        return new SharedOverlayPaneSettings
        {
            Visible = pane.Visible,
            X = posValid ? pane.X : null,
            Y = posValid ? pane.Y : null,
            PerRow = Math.Clamp(pane.PerRow, OverlayLayoutLimits.MinPerRow, OverlayLayoutLimits.MaxPerRow),
            Alpha = NormalizeAlpha(pane.Alpha),
            Locked = pane.Locked,
        };
    }
}

/// <summary>所有 ACR 全局共用的主浮窗（AI 控制与 AI 热键）位置与显示设置；null 槽位表示尚未从激活的 ACR 迁移。</summary>
[Serializable]
public sealed record SharedOverlaySettings
{
    public SharedOverlayPaneSettings? Controls { get; init; }
    public SharedOverlayPaneSettings? Hotkeys { get; init; }

    internal SharedOverlaySettings Normalize()
    {
        var controls = Controls?.Normalize(OverlayLayoutLimits.DefaultControlsPerRow);
        var hotkeys = Hotkeys?.Normalize(OverlayLayoutLimits.DefaultHotkeysPerRow);
        if (ReferenceEquals(controls, Controls) && ReferenceEquals(hotkeys, Hotkeys))
            return this;

        return this with { Controls = controls, Hotkeys = hotkeys };
    }

    internal SharedOverlaySettings WithAllAlpha(double alpha)
    {
        var normalizedAlpha = SharedOverlayPaneSettings.NormalizeAlpha(alpha);
        var controls = Controls is null || Controls.Alpha.Equals(normalizedAlpha)
            ? Controls
            : Controls with { Alpha = normalizedAlpha };
        var hotkeys = Hotkeys is null || Hotkeys.Alpha.Equals(normalizedAlpha)
            ? Hotkeys
            : Hotkeys with { Alpha = normalizedAlpha };
        if (ReferenceEquals(controls, Controls) && ReferenceEquals(hotkeys, Hotkeys))
            return this;

        return this with { Controls = controls, Hotkeys = hotkeys };
    }

    internal SharedOverlaySettings WithResetPositions()
    {
        var controls = Controls is null || (Controls.X is null && Controls.Y is null)
            ? Controls
            : Controls with { X = null, Y = null };
        var hotkeys = Hotkeys is null || (Hotkeys.X is null && Hotkeys.Y is null)
            ? Hotkeys
            : Hotkeys with { X = null, Y = null };
        if (ReferenceEquals(controls, Controls) && ReferenceEquals(hotkeys, Hotkeys))
            return this;

        return this with { Controls = controls, Hotkeys = hotkeys };
    }
}
