namespace AEAssist4.Config;

/// <summary>精简胶囊的可选内容。状态图标与展开按钮始终保留。</summary>
[Flags]
public enum CompactCapsuleItems
{
    None = 0,
    StatusText = 1 << 0,
    AcrName = 1 << 1,
    Toggle = 1 << 2,
    Stop = 1 << 3,
    ProactiveAttack = 1 << 4,
    Quick = 1 << 5,
    Settings = 1 << 6,
    Default = StatusText | Toggle | Stop | ProactiveAttack,
    All = Default | AcrName | Quick | Settings,
}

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
    public bool PositionLocked { get; init; }
    public bool Visible { get; init; } = true;
    public bool Compact { get; init; }
    public CompactCapsuleItems CompactItems { get; init; } = CompactCapsuleItems.Default;
    public CompactCapsuleSettings CompactFields { get; init; } = CompactCapsuleSettings.Default;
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

    internal static CompactCapsuleItems NormalizeCompactItems(CompactCapsuleItems items)
        => (items & ~CompactCapsuleItems.All) == 0 ? items : CompactCapsuleItems.Default;

    internal StatusCapsuleSettings Normalize()
    {
        var posValid = (X is null && Y is null) || (X is { } x && Y is { } y && float.IsFinite(x) && float.IsFinite(y));
        var scale = NormalizeScale(Scale);
        var backgroundAlpha = NormalizeBackgroundAlpha(BackgroundAlpha);
        var items = NormalizeCompactItems(CompactItems);
        if (posValid && scale.Equals(Scale) && backgroundAlpha.Equals(BackgroundAlpha) && items == CompactItems && CompactFields is not null)
            return this;

        return this with
        {
            X = posValid ? X : null,
            Y = posValid ? Y : null,
            CompactItems = items,
            CompactFields = CompactFields ?? CompactCapsuleSettings.Default,
            Scale = scale,
            BackgroundAlpha = backgroundAlpha,
        };
    }
}
