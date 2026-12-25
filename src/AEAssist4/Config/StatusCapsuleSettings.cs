namespace AEAssist4.Config;

// 状态胶囊属于宿主，所有职业共用；无坐标时贴主视口顶部居中。
[Serializable]
public sealed record StatusCapsuleSettings
{
    public const float MinScale = 0.7f;
    public const float MaxScale = 1.5f;
    public const float DefaultScale = 1.0f;
    public const float MinBackgroundAlpha = 0f;
    public const float MaxBackgroundAlpha = 1f;
    public const float DefaultBackgroundAlpha = 0.78f;

    public float? X { get; init; }
    public float? Y { get; init; }
    public bool Visible { get; init; } = true;
    public bool Compact { get; init; }
    public bool CompactHidesOverlays { get; init; }
    public bool ActivityCapsuleVisible { get; init; } = true;
    public float Scale { get; init; } = DefaultScale;
    public float BackgroundAlpha { get; init; } = DefaultBackgroundAlpha;

    internal static float NormalizeScale(float scale)
        => float.IsFinite(scale) && scale > 0f
            ? Math.Clamp(scale, MinScale, MaxScale)
            : DefaultScale;

    internal static float NormalizeBackgroundAlpha(float alpha)
        => float.IsFinite(alpha)
            ? Math.Clamp(alpha, MinBackgroundAlpha, MaxBackgroundAlpha)
            : DefaultBackgroundAlpha;

    internal StatusCapsuleSettings Normalize()
    {
        var posValid = (X is null && Y is null) || (X is { } x && Y is { } y && float.IsFinite(x) && float.IsFinite(y));
        var scale = NormalizeScale(Scale);
        var backgroundAlpha = NormalizeBackgroundAlpha(BackgroundAlpha);
        if (posValid && scale.Equals(Scale) && backgroundAlpha.Equals(BackgroundAlpha))
            return this;

        return this with
        {
            X = posValid ? X : null,
            Y = posValid ? Y : null,
            Scale = scale,
            BackgroundAlpha = backgroundAlpha,
        };
    }
}
